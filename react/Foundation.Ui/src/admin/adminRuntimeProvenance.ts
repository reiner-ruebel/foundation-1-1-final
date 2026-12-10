export const FOUNDATION_ADMIN_RUNTIME_PROVENANCE = {
  ticket: "s015-010-foundation-admin-lifecycle-row-actions",
  sourcePackage: "@corvendor/foundation-ui",
  sourceFiles: [
    "src/admin/UsersAdminPanel.tsx",
    "src/admin/RolesAdminPanel.tsx",
    "src/admin/CompaniesAdminPanel.tsx"
  ],
  rowActions: {
    users: ["Disable", "Enable", "Unlock", "Soft-delete", "Restore", "Reset 2FA"],
    roles: ["Manage permissions", "Soft-delete", "Restore"],
    companies: ["Soft-delete", "Restore"]
  }
} as const;
