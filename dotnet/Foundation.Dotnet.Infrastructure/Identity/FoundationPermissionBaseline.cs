using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed record FoundationBaselineGrant(string Role, string Permission);
public sealed record FoundationBaselinePreview(string Version, string Digest,
    IReadOnlyList<string> MissingDefinitions, IReadOnlyList<FoundationBaselineGrant> MissingGrants);
public sealed record FoundationBaselineInsertedPermission(Guid Id, string Name);
public sealed record FoundationBaselineInsertedGrant(Guid RoleId, Guid PermissionId);
public sealed record FoundationBaselineReceipt(Guid OperationId, string Version, string PreviewDigest,
    DateTime CreatedAtUtc, IReadOnlyList<FoundationBaselineInsertedPermission> Permissions,
    IReadOnlyList<FoundationBaselineInsertedGrant> Grants);

/// <summary>Explicit maintenance operation. Never creates accounts, roles or companies.</summary>
public static class FoundationPermissionBaseline
{
    public const string Version = "foundation-canonical-permission-baseline-v1";
    private const string AppliedEvent = "foundation.identity.permissionBaselineApplied";
    private const string RevertedEvent = "foundation.identity.permissionBaselineReverted";

    // Role policy belongs to the caller. Only canonical Foundation definitions are grantable here.
    public static async Task<FoundationBaselinePreview> PreviewAsync(FoundationDbContext db,
        IReadOnlyList<string> systemRoleNames, CancellationToken cancellationToken = default)
    {
        var state = await ReadAsync(db, systemRoleNames, cancellationToken);
        return state.Preview;
    }

    public static async Task<FoundationBaselineReceipt> ApplyAsync(FoundationDbContext db,
        IReadOnlyList<string> systemRoleNames, string expectedDigest, Guid operationId,
        CancellationToken cancellationToken = default)
    {
        RequireCleanContext(db);
        if (operationId == Guid.Empty) throw Rejected();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            if (await db.IdentityAuditEvents.AnyAsync(x => x.Id == operationId, cancellationToken)) throw Rejected();
            var state = await ReadAsync(db, systemRoleNames, cancellationToken);
            if (!string.Equals(expectedDigest, state.Preview.Digest, StringComparison.Ordinal)) throw Rejected();
            var now = DateTime.UtcNow;
            var inserted = new List<FoundationBaselineInsertedPermission>();
            foreach (var name in state.Preview.MissingDefinitions)
            {
                var definition = FoundationPermissionNames.Defaults.Single(x => x.Name == name);
                var permission = new FoundationPermission { Id = Guid.NewGuid(), Name = name,
                    DisplayName = definition.DisplayName, Group = definition.Group, Description = definition.Description,
                    IsSystemPermission = true, IsActive = true, CreatedAtUtc = now };
                db.Permissions.Add(permission);
                state.Permissions.Add(permission);
                inserted.Add(new(permission.Id, name));
            }
            var grants = state.Preview.MissingGrants.Select(x => new FoundationBaselineInsertedGrant(
                state.Roles.Single(r => r.Name == x.Role).Id, state.Permissions.Single(p => p.Name == x.Permission).Id)).ToArray();
            db.RolePermissions.AddRange(grants.Select(x => new FoundationRolePermission
                { RoleId = x.RoleId, PermissionId = x.PermissionId, CreatedAtUtc = now }));
            var receipt = new FoundationBaselineReceipt(operationId, Version, expectedDigest, now, inserted, grants);
            db.IdentityAuditEvents.Add(Audit(operationId, AppliedEvent, now, JsonSerializer.Serialize(receipt)));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return receipt;
        }
        catch { await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); throw; }
    }

    public static async Task<FoundationBaselineReceipt> ReadReceiptAsync(FoundationDbContext db, Guid operationId,
        CancellationToken cancellationToken = default)
    {
        var audit = await db.IdentityAuditEvents.AsNoTracking().SingleOrDefaultAsync(x => x.Id == operationId, cancellationToken);
        if (audit is null || audit.EventType != AppliedEvent || audit.ReasonCode != Version) throw Rejected();
        var receipt = JsonSerializer.Deserialize<FoundationBaselineReceipt>(audit.MetadataJson ?? "null");
        if (receipt is null || receipt.OperationId != operationId || receipt.Version != Version) throw Rejected();
        return receipt;
    }

    public static Task<bool> IsRevertedAsync(FoundationDbContext db, Guid operationId, CancellationToken cancellationToken = default)
    {
        var target = operationId.ToString("D");
        return db.IdentityAuditEvents.AsNoTracking().AnyAsync(x => x.EventType == RevertedEvent && x.TargetId == target, cancellationToken);
    }

    // Recovery consumes the durable database receipt, never operator-supplied row IDs.
    // Subsequent references to inserted permissions prevent recovery; no cascading cleanup.
    public static async Task RollbackAsync(FoundationDbContext db, Guid operationId,
        CancellationToken cancellationToken = default)
    {
        RequireCleanContext(db);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var receipt = await ReadReceiptAsync(db, operationId, cancellationToken);
            var target = operationId.ToString("D");
            if (await IsRevertedAsync(db, operationId, cancellationToken)) throw Rejected();
            foreach (var grant in receipt.Grants)
            {
                var row = await db.RolePermissions.SingleOrDefaultAsync(x => x.RoleId == grant.RoleId && x.PermissionId == grant.PermissionId, cancellationToken);
                if (row is null || row.CreatedAtUtc != receipt.CreatedAtUtc) throw Rejected();
                db.RolePermissions.Remove(row);
            }
            await db.SaveChangesAsync(cancellationToken);
            foreach (var permission in receipt.Permissions)
            {
                var row = await db.Permissions.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == permission.Id, cancellationToken);
                if (row is null || row.Name != permission.Name || row.CreatedAtUtc != receipt.CreatedAtUtc || row.UpdatedAtUtc is not null) throw Rejected();
                Validate(row, FoundationPermissionNames.Defaults.Single(x => x.Name == permission.Name));
                if (await db.RolePermissions.AnyAsync(x => x.PermissionId == row.Id, cancellationToken) ||
                    await db.UserPermissions.AnyAsync(x => x.PermissionId == row.Id, cancellationToken)) throw Rejected();
                db.Permissions.Remove(row);
            }
            var now = DateTime.UtcNow;
            db.IdentityAuditEvents.Add(Audit(Guid.NewGuid(), RevertedEvent, now, "{}", target));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch { await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); throw; }
    }

    private static async Task<State> ReadAsync(FoundationDbContext db, IReadOnlyList<string> roleNames, CancellationToken ct)
    {
        if (roleNames.Count == 0 || roleNames.Count > 16 || roleNames.Any(string.IsNullOrWhiteSpace) ||
            roleNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != roleNames.Count) throw Rejected();
        var normalizedRoles = roleNames.Select(x => x.ToUpperInvariant()).ToArray();
        var roles = await db.Roles.IgnoreQueryFilters().AsNoTracking()
            .Where(x => normalizedRoles.Contains(x.NormalizedName!) || normalizedRoles.Contains(x.Name!.ToUpper())).ToListAsync(ct);
        if (roles.Count != roleNames.Count || roles.Any(x => !roleNames.Contains(x.Name!, StringComparer.Ordinal) ||
            x.NormalizedName != x.Name!.ToUpperInvariant() || !x.IsActive || x.IsDeleted || !x.IsSystemRole)) throw Rejected();
        var names = FoundationPermissionNames.Defaults.Select(x => x.Name.ToLowerInvariant()).ToArray();
        var permissions = await db.Permissions.IgnoreQueryFilters().AsNoTracking()
            .Where(x => names.Contains(x.Name.ToLower())).ToListAsync(ct);
        foreach (var permission in permissions)
        {
            var definition = FoundationPermissionNames.Defaults.SingleOrDefault(x => x.Name == permission.Name);
            if (definition is null) throw Rejected();
            Validate(permission, definition);
        }
        if (permissions.Select(x => x.Name).Distinct(StringComparer.Ordinal).Count() != permissions.Count) throw Rejected();
        var permissionIds = permissions.Select(x => x.Id).ToArray();
        var roleIds = roles.Select(x => x.Id).ToArray();
        var grants = await db.RolePermissions.AsNoTracking()
            .Where(x => roleIds.Contains(x.RoleId) && permissionIds.Contains(x.PermissionId)).ToListAsync(ct);
        var missingDefinitions = FoundationPermissionNames.Defaults.Select(x => x.Name)
            .Except(permissions.Select(x => x.Name), StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var missingGrants = (from role in roles.OrderBy(x => x.Name, StringComparer.Ordinal)
            from definition in FoundationPermissionNames.Defaults.OrderBy(x => x.Name, StringComparer.Ordinal)
            let permission = permissions.SingleOrDefault(x => x.Name == definition.Name)
            where permission is null || !grants.Any(x => x.RoleId == role.Id && x.PermissionId == permission.Id)
            select new FoundationBaselineGrant(role.Name!, definition.Name)).ToArray();
        var canonical = JsonSerializer.Serialize(new { Version,
            Definitions = FoundationPermissionNames.Defaults.OrderBy(x => x.Name, StringComparer.Ordinal),
            Roles = roles.OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => new { x.Id, x.Name, x.NormalizedName, x.IsSystemRole, x.IsActive, x.IsDeleted }),
            Permissions = permissions.OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => new { x.Id, x.Name, x.DisplayName, x.Group, x.Description, x.CreatedAtUtc, x.UpdatedAtUtc }),
            Grants = grants.OrderBy(x => x.RoleId).ThenBy(x => x.PermissionId).Select(x => new { x.RoleId, x.PermissionId, x.CreatedAtUtc }),
            MissingDefinitions = missingDefinitions, MissingGrants = missingGrants });
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        return new(new(Version, digest, missingDefinitions, missingGrants), roles, permissions);
    }

    private static void Validate(FoundationPermission row, PermissionDefinitionDto definition)
    {
        if (!row.IsActive || row.IsDeleted || !row.IsSystemPermission || row.DisplayName != definition.DisplayName ||
            row.Group != definition.Group || row.Description != definition.Description) throw Rejected();
    }
    private static void RequireCleanContext(FoundationDbContext db)
    {
        if (db.ChangeTracker.HasChanges() || db.Database.CurrentTransaction is not null) throw Rejected();
        db.ChangeTracker.Clear();
    }
    private static FoundationIdentityAuditEvent Audit(Guid id, string type, DateTime now, string metadata, string? target = null) => new()
    {
        Id = id, EventType = type, EventFamily = "Authorization", Outcome = "Success", ReasonCode = Version,
        OccurredAtUtc = now, CreatedAtUtc = now, TargetType = "PermissionBaseline", TargetId = target ?? id.ToString("D"), MetadataJson = metadata
    };
    private static InvalidOperationException Rejected() => new("Permission baseline operation rejected; no conflicting rows will be rewritten.");
    private sealed record State(FoundationBaselinePreview Preview, List<FoundationRole> Roles, List<FoundationPermission> Permissions);
}
