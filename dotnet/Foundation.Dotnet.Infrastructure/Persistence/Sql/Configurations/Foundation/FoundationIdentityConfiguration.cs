using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class FoundationUserConfiguration : IEntityTypeConfiguration<FoundationUser>
{
    public void Configure(EntityTypeBuilder<FoundationUser> builder)
    {
        builder.ToTable("Users", "Foundation");
        builder.Property(user => user.Id).ValueGeneratedNever();
        builder.Property(user => user.DisplayName).HasMaxLength(256);
        builder.Property(user => user.FirstName).HasMaxLength(128);
        builder.Property(user => user.LastName).HasMaxLength(128);
        builder.Property(user => user.CreatedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Required).HasColumnType("datetime2(7)");
        builder.Property(user => user.UpdatedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.PendingImportProfileEditedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.PendingCredentialAttemptLeaseExpiresAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.PendingCredentialClaimTokenHash).HasMaxLength(64).IsUnicode(false);
        builder.Property(user => user.PendingCredentialClaimExpiresAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.EmailChangePendingAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.DeletedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.TwoFactorRequiredAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.TwoFactorEnrollmentCompletedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.InvitationSentAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.InvitationAcceptedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.ActivationExpiresAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.ActivationRevokedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.PasswordPolicyConfirmedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(user => user.NormalAccessTokenVersion).HasMaxLength(64);
        builder.Property(user => user.InvitationDeliveryMessageId).HasMaxLength(128);
        builder.HasOne(user => user.DefaultCompany)
            .WithMany()
            .HasForeignKey(user => user.DefaultCompanyId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(user => user.IsDeleted);
        builder.HasIndex(user => user.IsActive);
        builder.HasIndex(user => user.TwoFactorRequired);
        builder.HasIndex(user => user.ActivationExpiresAtUtc);
        builder.HasIndex(user => user.InvitationAcceptedAtUtc);
        builder.HasIndex(user => user.ActivationRevokedAtUtc);
        builder.HasIndex(user => user.PasswordChangeRequired);
    }
}

internal sealed class FoundationRoleConfiguration : IEntityTypeConfiguration<FoundationRole>
{
    public void Configure(EntityTypeBuilder<FoundationRole> builder)
    {
        builder.ToTable("Roles", "Foundation");
        builder.Property(role => role.Id).ValueGeneratedNever();
        builder.Property(role => role.Description).HasMaxLength(1024);
        builder.Property(role => role.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(role => role.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(role => role.DeletedAtUtc).HasColumnType("datetime2(7)");
        builder.HasIndex(role => role.IsSystemRole);
        builder.HasIndex(role => role.IsDeleted);
    }
}

internal sealed class FoundationUserRoleConfiguration : IEntityTypeConfiguration<FoundationUserRole>
{
    public void Configure(EntityTypeBuilder<FoundationUserRole> builder) => builder.ToTable("UserRoles", "Foundation");
}

internal sealed class FoundationUserClaimConfiguration : IEntityTypeConfiguration<FoundationUserClaim>
{
    public void Configure(EntityTypeBuilder<FoundationUserClaim> builder) => builder.ToTable("UserClaims", "Foundation");
}

internal sealed class FoundationRoleClaimConfiguration : IEntityTypeConfiguration<FoundationRoleClaim>
{
    public void Configure(EntityTypeBuilder<FoundationRoleClaim> builder) => builder.ToTable("RoleClaims", "Foundation");
}

internal sealed class FoundationUserLoginConfiguration : IEntityTypeConfiguration<FoundationUserLogin>
{
    public void Configure(EntityTypeBuilder<FoundationUserLogin> builder) => builder.ToTable("UserLogins", "Foundation");
}

internal sealed class FoundationUserTokenConfiguration : IEntityTypeConfiguration<FoundationUserToken>
{
    public void Configure(EntityTypeBuilder<FoundationUserToken> builder) => builder.ToTable("UserTokens", "Foundation");
}

internal sealed class FoundationCompanyConfiguration : IEntityTypeConfiguration<FoundationCompany>
{
    public void Configure(EntityTypeBuilder<FoundationCompany> builder)
    {
        builder.ToTable("Companies", "Foundation");
        builder.HasKey(company => company.Id);
        builder.Property(company => company.Id).ValueGeneratedNever();
        builder.Property(company => company.Name).HasMaxLength(256).IsRequired();
        builder.Property(company => company.ConcurrencyStamp).HasMaxLength(256).IsConcurrencyToken();
        builder.Property(company => company.DisplayName).HasMaxLength(256);
        builder.Property(company => company.ExternalCode).HasMaxLength(128);
        builder.Property(company => company.Kind)
            .HasConversion<int>()
            .HasDefaultValue(FoundationCompanyNodeKind.Company)
            .HasSentinel((FoundationCompanyNodeKind)0);
        builder.Property(company => company.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(company => company.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(company => company.DeletedAtUtc).HasColumnType("datetime2(7)");
        builder.HasOne(company => company.ParentCompany)
            .WithMany(company => company.Children)
            .HasForeignKey(company => company.ParentCompanyId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(company => company.Name).IsUnique();
        builder.HasIndex(company => company.ExternalCode);
        builder.HasIndex(company => company.Kind);
        builder.HasIndex(company => company.IsDeleted);
        builder.HasIndex(company => company.ParentCompanyId);
        builder.HasIndex(company => new { company.ParentCompanyId, company.IsDeleted, company.IsActive });
        builder.HasIndex(company => new { company.ParentCompanyId, company.Name });
    }
}

internal sealed class FoundationUserCompanyConfiguration : IEntityTypeConfiguration<FoundationUserCompany>
{
    public void Configure(EntityTypeBuilder<FoundationUserCompany> builder)
    {
        builder.ToTable("UserCompanies", "Foundation");
        builder.HasKey(item => new { item.UserId, item.CompanyId });
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.HasOne(item => item.User)
            .WithMany(user => user.Companies)
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.Company)
            .WithMany(company => company.Users)
            .HasForeignKey(item => item.CompanyId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(item => new { item.UserId, item.IsDefault });
        builder.HasIndex(item => item.CompanyId);
    }
}

internal sealed class FoundationPermissionConfiguration : IEntityTypeConfiguration<FoundationPermission>
{
    public void Configure(EntityTypeBuilder<FoundationPermission> builder)
    {
        builder.ToTable("Permissions", "Foundation");
        builder.HasKey(permission => permission.Id);
        builder.Property(permission => permission.Id).ValueGeneratedNever();
        builder.Property(permission => permission.Name).HasMaxLength(256).IsRequired();
        builder.Property(permission => permission.DisplayName).HasMaxLength(256).IsRequired();
        builder.Property(permission => permission.Description).HasMaxLength(1024);
        builder.Property(permission => permission.Group).HasMaxLength(128).IsRequired();
        builder.Property(permission => permission.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(permission => permission.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.HasIndex(permission => permission.Name).IsUnique();
        builder.HasIndex(permission => new { permission.Group, permission.Name });
        builder.HasIndex(permission => permission.IsDeleted);
    }
}

internal sealed class FoundationRolePermissionConfiguration : IEntityTypeConfiguration<FoundationRolePermission>
{
    public void Configure(EntityTypeBuilder<FoundationRolePermission> builder)
    {
        builder.ToTable("RolePermissions", "Foundation");
        builder.HasKey(item => new { item.RoleId, item.PermissionId });
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.HasOne(item => item.Role)
            .WithMany(role => role.Permissions)
            .HasForeignKey(item => item.RoleId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.Permission)
            .WithMany(permission => permission.Roles)
            .HasForeignKey(item => item.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(item => item.PermissionId);
    }
}

internal sealed class FoundationUserPermissionConfiguration : IEntityTypeConfiguration<FoundationUserPermission>
{
    public void Configure(EntityTypeBuilder<FoundationUserPermission> builder)
    {
        builder.ToTable("UserPermissions", "Foundation");
        builder.HasKey(item => new { item.UserId, item.PermissionId });
        builder.Property(item => item.State).HasConversion<string>().HasMaxLength(32);
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.HasOne(item => item.User)
            .WithMany(user => user.PermissionOverrides)
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.Permission)
            .WithMany(permission => permission.Users)
            .HasForeignKey(item => item.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(item => item.PermissionId);
    }
}

internal sealed class FoundationIdentityAuditEventConfiguration : IEntityTypeConfiguration<FoundationIdentityAuditEvent>
{
    public void Configure(EntityTypeBuilder<FoundationIdentityAuditEvent> builder)
    {
        builder.ToTable("IdentityAuditEvents", "Foundation");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.OccurredAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.EventType).HasMaxLength(128).IsRequired();
        builder.Property(item => item.Outcome).HasMaxLength(64).IsRequired();
        builder.Property(item => item.EventFamily).HasMaxLength(64);
        builder.Property(item => item.FailureReasonBucket).HasMaxLength(128);
        builder.Property(item => item.AuthPhase).HasMaxLength(64);
        builder.Property(item => item.AuthFlow).HasMaxLength(64);
        builder.Property(item => item.ActorUserName).HasMaxLength(256);
        builder.Property(item => item.TargetType).HasMaxLength(128);
        builder.Property(item => item.TargetId).HasMaxLength(128);
        builder.Property(item => item.TargetDisplayName).HasMaxLength(512);
        builder.Property(item => item.ReasonCode).HasMaxLength(128);
        builder.Property(item => item.ReasonText).HasMaxLength(1024);
        builder.Property(item => item.CorrelationId).HasMaxLength(128);
        builder.Property(item => item.TraceId).HasMaxLength(128);
        var metadataProperty = builder.Property(item => item.MetadataJson).HasColumnType("nvarchar(max)");
        metadataProperty.Metadata.SetMaxLength(null);
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.HasIndex(item => item.OccurredAtUtc);
        builder.HasIndex(item => item.EventType);
        builder.HasIndex(item => item.EventFamily);
        builder.HasIndex(item => item.Outcome);
        builder.HasIndex(item => item.ActorUserId);
        builder.HasIndex(item => item.TargetUserId);
        builder.HasIndex(item => item.CompanyId);
        builder.HasIndex(item => new { item.EventFamily, item.OccurredAtUtc });
        builder.HasIndex(item => new { item.EventType, item.OccurredAtUtc });
        builder.HasIndex(item => new { item.TargetType, item.TargetId });
        builder.HasIndex(item => item.CorrelationId);
        builder.HasIndex(item => item.TraceId);
    }
}

internal sealed class FoundationRefreshTokenConfiguration : IEntityTypeConfiguration<FoundationRefreshToken>
{
    public void Configure(EntityTypeBuilder<FoundationRefreshToken> builder)
    {
        builder.ToTable("RefreshTokens", "Foundation");
        builder.HasKey(token => token.Id);
        builder.Property(token => token.Id).ValueGeneratedNever();
        builder.Property(token => token.TokenHash).HasMaxLength(128).IsUnicode(false).IsRequired();
        builder.Property(token => token.Purpose).HasMaxLength(32).IsRequired()
            .HasDefaultValue(FoundationTokenPurposes.Interactive);
        builder.Property(token => token.ClientCompanyId);
        builder.Property(token => token.GrantRootId);
        builder.Property(token => token.GrantRevokedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(token => token.ReplacedByTokenHash).HasMaxLength(128).IsUnicode(false);
        builder.Property(token => token.CreatedByIp).HasMaxLength(128);
        builder.Property(token => token.RevokedByIp).HasMaxLength(128);
        builder.Property(token => token.UserAgent).HasMaxLength(1024);
        builder.Property(token => token.ReasonRevoked).HasMaxLength(1024);
        builder.Property(token => token.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(token => token.ExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(token => token.RevokedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(token => token.ImpersonationSessionId);
        builder.HasOne(token => token.User)
            .WithMany(user => user.RefreshTokens)
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(token => token.TokenHash).IsUnique();
        builder.HasIndex(token => new { token.UserId, token.ExpiresAtUtc });
        builder.HasIndex(token => token.ImpersonationSessionId);
    }
}

internal sealed class FoundationImpersonationSessionConfiguration : IEntityTypeConfiguration<FoundationImpersonationSession>
{
    public void Configure(EntityTypeBuilder<FoundationImpersonationSession> builder)
    {
        builder.ToTable("ImpersonationSessions", "Foundation");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.StartedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.AbsoluteExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.EndedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.StartReason).HasMaxLength(64).IsRequired();
        builder.Property(item => item.EndReason).HasMaxLength(64);
        builder.Property(item => item.CorrelationId).HasMaxLength(128);
        builder.HasOne<FoundationUser>()
            .WithMany()
            .HasForeignKey(item => item.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FoundationUser>()
            .WithMany()
            .HasForeignKey(item => item.EffectiveUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => item.ActorUserId)
            .IsUnique()
            .HasFilter("[EndedAtUtc] IS NULL");
        builder.HasIndex(item => item.EffectiveUserId)
            .IsUnique()
            .HasFilter("[EndedAtUtc] IS NULL");
        builder.HasIndex(item => item.EffectiveSessionId).IsUnique();
        builder.HasIndex(item => item.AbsoluteExpiresAtUtc);
    }
}

internal sealed class FoundationImpersonationTransitionConfiguration : IEntityTypeConfiguration<FoundationImpersonationTransition>
{
    public void Configure(EntityTypeBuilder<FoundationImpersonationTransition> builder)
    {
        builder.ToTable("ImpersonationTransitions", "Foundation");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.TokenHash).HasMaxLength(128).IsUnicode(false).IsRequired();
        builder.Property(item => item.Kind).HasMaxLength(16).IsRequired();
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.ExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.ConsumedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.CorrelationId).HasMaxLength(128);
        builder.HasIndex(item => item.TokenHash).IsUnique();
        builder.HasIndex(item => new { item.BoundSessionId, item.Kind, item.ExpiresAtUtc });
        builder.HasIndex(item => item.ImpersonationSessionId);
    }
}
