using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Cardo.Data.Migrations.Idp
{
    /// <inheritdoc />
    public partial class IdpInitial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "idp");

            migrationBuilder.EnsureSchema(
                name: "oidc");

            migrationBuilder.EnsureSchema(
                name: "identity");

            migrationBuilder.CreateTable(
                name: "audit_events",
                schema: "idp",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    actor_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    result = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    target_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    target_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    detail = table.Column<string>(type: "jsonb", nullable: true),
                    ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    request_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    before_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    after_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "clients",
                schema: "oidc",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    consent_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    allow_offline_access = table.Column<bool>(type: "boolean", nullable: false),
                    access_token_lifetime_seconds = table.Column<int>(type: "integer", nullable: true),
                    id_token_lifetime_seconds = table.Column<int>(type: "integer", nullable: true),
                    refresh_token_lifetime_days = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clients", x => x.id);
                    table.CheckConstraint("ck_oidc_clients_consent_mode", "consent_mode IN ('user','preauthorized')");
                    table.CheckConstraint("ck_oidc_clients_type", "type IN ('web','spa','native','device','service')");
                });

            migrationBuilder.CreateTable(
                name: "login_challenges",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purpose = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    auth_method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    amr = table.Column<string[]>(type: "text[]", nullable: false),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    cookie_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_login_challenges", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "resources",
                schema: "oidc",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    identifier = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    access_token_lifetime_seconds = table.Column<int>(type: "integer", nullable: true),
                    include_email_claim = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    include_groups_claim = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_resources", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "roles",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    is_builtin = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "settings",
                schema: "idp",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    value = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_settings", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "signing_keys",
                schema: "oidc",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kid = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    alg = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    public_jwk = table.Column<string>(type: "text", nullable: false),
                    private_key_protected = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    retire_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_signing_keys", x => x.id);
                    table.CheckConstraint("ck_oidc_signing_key_status", "status IN ('active','retiring','retired')");
                });

            migrationBuilder.CreateTable(
                name: "user_groups",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_groups", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    normalized_user_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    mfa_required = table.Column<bool>(type: "boolean", nullable: true),
                    failed_login_count = table.Column<int>(type: "integer", nullable: false),
                    locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    mfa_failed_count = table.Column<int>(type: "integer", nullable: false),
                    mfa_locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    email_verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_login_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.CheckConstraint("ck_users_status", "status IN ('pending', 'active', 'disabled')");
                });

            migrationBuilder.CreateTable(
                name: "client_redirect_uris",
                schema: "oidc",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uri = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_redirect_uris", x => x.id);
                    table.CheckConstraint("ck_oidc_redirect_kind", "kind IN ('redirect','post_logout')");
                    table.ForeignKey(
                        name: "fk_client_redirect_uris_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "oidc",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "client_secrets",
                schema: "oidc",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    secret_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    hint = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_secrets", x => x.id);
                    table.ForeignKey(
                        name: "fk_client_secrets_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "oidc",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "client_allowed_resources",
                schema: "oidc",
                columns: table => new
                {
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_allowed_resources", x => new { x.client_id, x.resource_id });
                    table.ForeignKey(
                        name: "fk_client_allowed_resources_oidc_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "oidc",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_client_allowed_resources_oidc_resources_resource_id",
                        column: x => x.resource_id,
                        principalSchema: "oidc",
                        principalTable: "resources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "scopes",
                schema: "oidc",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: true),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    is_builtin = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scopes", x => x.id);
                    table.ForeignKey(
                        name: "fk_scopes_resources_resource_id",
                        column: x => x.resource_id,
                        principalSchema: "oidc",
                        principalTable: "resources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "role_permissions",
                schema: "identity",
                columns: table => new
                {
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    permission = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_role_permissions", x => new { x.role_id, x.permission });
                    table.ForeignKey(
                        name: "fk_role_permissions_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "identity",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "consents",
                schema: "oidc",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: true),
                    scope_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_consents", x => x.id);
                    table.ForeignKey(
                        name: "fk_consents_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "oidc",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_consents_oidc_resources_resource_id",
                        column: x => x.resource_id,
                        principalSchema: "oidc",
                        principalTable: "resources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_consents_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "credentials",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    secret = table.Column<string>(type: "text", nullable: false),
                    metadata = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credentials", x => x.id);
                    table.ForeignKey(
                        name: "fk_credentials_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "group_members",
                schema: "identity",
                columns: table => new
                {
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_members", x => new { x.group_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_group_members_user_groups_group_id",
                        column: x => x.group_id,
                        principalSchema: "identity",
                        principalTable: "user_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_group_members_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mfa_recovery_codes",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code_hash = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mfa_recovery_codes", x => x.id);
                    table.ForeignKey(
                        name: "fk_mfa_recovery_codes_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "one_time_tokens",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_one_time_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_one_time_tokens_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "passkeys",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credential_id = table.Column<byte[]>(type: "bytea", nullable: false),
                    public_key = table.Column<byte[]>(type: "bytea", nullable: false),
                    sign_count = table.Column<long>(type: "bigint", nullable: false),
                    transports = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    aaguid = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    is_discoverable = table.Column<bool>(type: "boolean", nullable: false),
                    mfa_eligible = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_passkeys", x => x.id);
                    table.ForeignKey(
                        name: "fk_passkeys_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "role_assignments",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_role_assignments", x => x.id);
                    table.CheckConstraint("ck_role_assignments_principal", "(user_id IS NOT NULL) <> (group_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_role_assignments_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "identity",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_role_assignments_user_groups_group_id",
                        column: x => x.group_id,
                        principalSchema: "identity",
                        principalTable: "user_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_role_assignments_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "client_allowed_scopes",
                schema: "oidc",
                columns: table => new
                {
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_allowed_scopes", x => new { x.client_id, x.scope_id });
                    table.ForeignKey(
                        name: "fk_client_allowed_scopes_oidc_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "oidc",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_client_allowed_scopes_oidc_scopes_scope_id",
                        column: x => x.scope_id,
                        principalSchema: "oidc",
                        principalTable: "scopes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_action_occurred_at",
                schema: "idp",
                table: "audit_events",
                columns: new[] { "action", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_actor_id",
                schema: "idp",
                table: "audit_events",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_occurred_at",
                schema: "idp",
                table: "audit_events",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_client_allowed_resources_resource_id",
                schema: "oidc",
                table: "client_allowed_resources",
                column: "resource_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_allowed_scopes_scope_id",
                schema: "oidc",
                table: "client_allowed_scopes",
                column: "scope_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_redirect_uris_client_id_kind_uri",
                schema: "oidc",
                table: "client_redirect_uris",
                columns: new[] { "client_id", "kind", "uri" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_client_secrets_client_id_revoked_at",
                schema: "oidc",
                table: "client_secrets",
                columns: new[] { "client_id", "revoked_at" });

            migrationBuilder.CreateIndex(
                name: "ix_client_secrets_secret_hash",
                schema: "oidc",
                table: "client_secrets",
                column: "secret_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clients_client_id",
                schema: "oidc",
                table: "clients",
                column: "client_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clients_enabled",
                schema: "oidc",
                table: "clients",
                column: "enabled");

            migrationBuilder.CreateIndex(
                name: "ix_consents_client_id",
                schema: "oidc",
                table: "consents",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_consents_resource_id",
                schema: "oidc",
                table: "consents",
                column: "resource_id");

            migrationBuilder.CreateIndex(
                name: "ix_consents_user_id_client_id_scope_name",
                schema: "oidc",
                table: "consents",
                columns: new[] { "user_id", "client_id", "scope_name" },
                unique: true,
                filter: "revoked_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_credentials_user_id_type",
                schema: "identity",
                table: "credentials",
                columns: new[] { "user_id", "type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_group_members_user_id",
                schema: "identity",
                table: "group_members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_login_challenges_expires_at",
                schema: "identity",
                table: "login_challenges",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_login_challenges_user_id",
                schema: "identity",
                table: "login_challenges",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_mfa_recovery_codes_used_at",
                schema: "identity",
                table: "mfa_recovery_codes",
                column: "used_at");

            migrationBuilder.CreateIndex(
                name: "ix_mfa_recovery_codes_user_id",
                schema: "identity",
                table: "mfa_recovery_codes",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_one_time_tokens_expires_at",
                schema: "identity",
                table: "one_time_tokens",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_one_time_tokens_token_hash",
                schema: "identity",
                table: "one_time_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_one_time_tokens_user_id_kind",
                schema: "identity",
                table: "one_time_tokens",
                columns: new[] { "user_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "ix_passkeys_credential_id",
                schema: "identity",
                table: "passkeys",
                column: "credential_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_passkeys_user_id",
                schema: "identity",
                table: "passkeys",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_resources_enabled",
                schema: "oidc",
                table: "resources",
                column: "enabled");

            migrationBuilder.CreateIndex(
                name: "ix_resources_identifier",
                schema: "oidc",
                table: "resources",
                column: "identifier",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_role_assignments_group_id",
                schema: "identity",
                table: "role_assignments",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "ix_role_assignments_role_id_group_id",
                schema: "identity",
                table: "role_assignments",
                columns: new[] { "role_id", "group_id" },
                unique: true,
                filter: "group_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_role_assignments_role_id_user_id",
                schema: "identity",
                table: "role_assignments",
                columns: new[] { "role_id", "user_id" },
                unique: true,
                filter: "user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_role_assignments_user_id",
                schema: "identity",
                table: "role_assignments",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_roles_normalized_name",
                schema: "identity",
                table: "roles",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_scopes_name",
                schema: "oidc",
                table: "scopes",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_scopes_resource_id",
                schema: "oidc",
                table: "scopes",
                column: "resource_id");

            migrationBuilder.CreateIndex(
                name: "ix_signing_keys_kid",
                schema: "oidc",
                table: "signing_keys",
                column: "kid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_signing_keys_status",
                schema: "oidc",
                table: "signing_keys",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_user_groups_normalized_name",
                schema: "identity",
                table: "user_groups",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_normalized_email",
                schema: "identity",
                table: "users",
                column: "normalized_email",
                unique: true,
                filter: "normalized_email IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_users_normalized_user_name",
                schema: "identity",
                table: "users",
                column: "normalized_user_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_status",
                schema: "identity",
                table: "users",
                column: "status");

            // 运行面表由 Dapper 独占，EF 模型不映射，因此在这里一次性建表。
            migrationBuilder.Sql(
                """
                CREATE TABLE identity.sessions (
                    sid uuid NOT NULL,
                    handle uuid NOT NULL,
                    user_id uuid NOT NULL,
                    ip character varying(64),
                    user_agent character varying(512),
                    device character varying(64),
                    browser character varying(64),
                    os character varying(64),
                    auth_method character varying(32) NOT NULL,
                    amr jsonb DEFAULT '[]'::jsonb NOT NULL,
                    created_at timestamp with time zone NOT NULL,
                    last_seen_at timestamp with time zone NOT NULL,
                    expires_at timestamp with time zone NOT NULL,
                    revoked_at timestamp with time zone,
                    absolute_expires_at timestamp with time zone NOT NULL,
                    elevated_at timestamp with time zone,
                    elevated_method character varying(16),
                    CONSTRAINT pk_sessions PRIMARY KEY (sid),
                    CONSTRAINT ux_sessions_handle UNIQUE (handle),
                    CONSTRAINT fk_sessions_users_user_id FOREIGN KEY (user_id)
                        REFERENCES identity.users (id) ON DELETE CASCADE
                );
                CREATE INDEX ix_sessions_expires_at ON identity.sessions (expires_at);
                CREATE INDEX ix_sessions_user_id ON identity.sessions (user_id);

                CREATE TABLE identity.authorization_requests (
                    request_id uuid NOT NULL,
                    client_db_id uuid NOT NULL,
                    client_id character varying(64) NOT NULL,
                    user_id uuid,
                    sid uuid,
                    redirect_uri character varying(2048) NOT NULL,
                    requested_scope character varying(2048) NOT NULL,
                    granted_scope character varying(2048),
                    resource_identifier character varying(512),
                    state character varying(2048),
                    nonce character varying(512),
                    code_challenge character varying(128),
                    code_challenge_method character varying(16),
                    prompt character varying(128),
                    max_age integer,
                    browser_nonce character varying(64) NOT NULL,
                    status character varying(24) NOT NULL,
                    offline_access_granted boolean DEFAULT false NOT NULL,
                    auth_time timestamp with time zone,
                    amr jsonb,
                    created_at timestamp with time zone NOT NULL,
                    expires_at timestamp with time zone NOT NULL,
                    consumed_at timestamp with time zone,
                    CONSTRAINT pk_authorization_requests PRIMARY KEY (request_id),
                    CONSTRAINT ck_authorization_requests_status CHECK (
                        status IN ('pending', 'login', 'consent', 'approved', 'denied', 'consumed', 'expired'))
                );
                CREATE INDEX ix_authorization_requests_expires_at ON identity.authorization_requests (expires_at);
                CREATE INDEX ix_authorization_requests_user_id ON identity.authorization_requests (user_id);

                CREATE TABLE identity.authorization_codes (
                    id uuid NOT NULL,
                    code_hash character varying(64) NOT NULL,
                    client_id character varying(64) NOT NULL,
                    user_id uuid NOT NULL,
                    sid uuid NOT NULL,
                    redirect_uri character varying(2048) NOT NULL,
                    scope character varying(2048) NOT NULL,
                    resource_identifier character varying(512),
                    nonce character varying(512),
                    code_challenge character varying(128) NOT NULL,
                    code_challenge_method character varying(16) NOT NULL,
                    offline_access_granted boolean DEFAULT false NOT NULL,
                    auth_time timestamp with time zone NOT NULL,
                    amr jsonb,
                    family_id uuid NOT NULL,
                    created_at timestamp with time zone NOT NULL,
                    expires_at timestamp with time zone NOT NULL,
                    used_at timestamp with time zone,
                    CONSTRAINT pk_authorization_codes PRIMARY KEY (id),
                    CONSTRAINT ck_authorization_codes_pkce CHECK (code_challenge_method = 'S256')
                );
                CREATE UNIQUE INDEX ix_authorization_codes_code_hash ON identity.authorization_codes (code_hash);
                CREATE INDEX ix_authorization_codes_expires_at ON identity.authorization_codes (expires_at);
                CREATE INDEX ix_authorization_codes_family_id ON identity.authorization_codes (family_id);

                CREATE TABLE identity.access_tokens (
                    id uuid NOT NULL,
                    token_hash character varying(64) NOT NULL,
                    client_id character varying(64) NOT NULL,
                    user_id uuid,
                    sid uuid,
                    resource_identifier character varying(512) NOT NULL,
                    scope character varying(2048) NOT NULL,
                    source character varying(32) NOT NULL,
                    family_id uuid,
                    authorization_code_id uuid,
                    parent_token_id uuid,
                    auth_time timestamp with time zone,
                    created_at timestamp with time zone NOT NULL,
                    expires_at timestamp with time zone NOT NULL,
                    revoked_at timestamp with time zone,
                    CONSTRAINT pk_access_tokens PRIMARY KEY (id),
                    CONSTRAINT ck_access_tokens_principal CHECK (NOT (user_id IS NOT NULL AND sid IS NULL)),
                    CONSTRAINT ck_access_tokens_source CHECK (
                        source IN ('authorization_code', 'refresh_token', 'client_credentials',
                                   'device_code', 'token_exchange'))
                );
                CREATE UNIQUE INDEX ix_access_tokens_token_hash ON identity.access_tokens (token_hash);
                CREATE INDEX ix_access_tokens_authorization_code_id ON identity.access_tokens (authorization_code_id);
                CREATE INDEX ix_access_tokens_expires_at ON identity.access_tokens (expires_at);
                CREATE INDEX ix_access_tokens_family_id ON identity.access_tokens (family_id);
                CREATE INDEX ix_access_tokens_sid ON identity.access_tokens (sid);
                CREATE INDEX ix_access_tokens_user_id ON identity.access_tokens (user_id);

                CREATE TABLE identity.refresh_tokens (
                    id uuid NOT NULL,
                    token_hash character varying(64) NOT NULL,
                    family_id uuid NOT NULL,
                    client_id character varying(64) NOT NULL,
                    user_id uuid NOT NULL,
                    sid uuid NOT NULL,
                    resource_identifier character varying(512) NOT NULL,
                    scope character varying(2048) NOT NULL,
                    nonce character varying(512),
                    auth_time timestamp with time zone NOT NULL,
                    amr jsonb,
                    created_at timestamp with time zone NOT NULL,
                    expires_at timestamp with time zone NOT NULL,
                    used_at timestamp with time zone,
                    rotated_to uuid,
                    revoked_at timestamp with time zone,
                    reuse_detected_at timestamp with time zone,
                    CONSTRAINT pk_refresh_tokens PRIMARY KEY (id)
                );
                CREATE UNIQUE INDEX ix_refresh_tokens_token_hash ON identity.refresh_tokens (token_hash);
                CREATE INDEX ix_refresh_tokens_expires_at ON identity.refresh_tokens (expires_at);
                CREATE INDEX ix_refresh_tokens_family_id ON identity.refresh_tokens (family_id);
                CREATE INDEX ix_refresh_tokens_sid ON identity.refresh_tokens (sid);
                CREATE INDEX ix_refresh_tokens_user_id ON identity.refresh_tokens (user_id);

                CREATE TABLE identity.device_codes (
                    id uuid NOT NULL,
                    device_code_hash character varying(64) NOT NULL,
                    user_code character varying(16) NOT NULL,
                    client_id character varying(64) NOT NULL,
                    user_id uuid,
                    sid uuid,
                    scope character varying(2048) NOT NULL,
                    resource_identifier character varying(512),
                    status character varying(16) NOT NULL,
                    interval_seconds integer NOT NULL,
                    last_polled_at timestamp with time zone,
                    auth_time timestamp with time zone,
                    amr jsonb,
                    created_at timestamp with time zone NOT NULL,
                    expires_at timestamp with time zone NOT NULL,
                    approved_at timestamp with time zone,
                    granted_scope character varying(2048),
                    offline_access_granted boolean DEFAULT false NOT NULL,
                    CONSTRAINT pk_device_codes PRIMARY KEY (id),
                    CONSTRAINT ck_device_codes_interval CHECK (interval_seconds > 0),
                    CONSTRAINT ck_device_codes_status CHECK (
                        status IN ('pending', 'approved', 'denied', 'consumed', 'expired'))
                );
                CREATE UNIQUE INDEX ix_device_codes_device_code_hash ON identity.device_codes (device_code_hash);
                CREATE INDEX ix_device_codes_expires_at ON identity.device_codes (expires_at);
                CREATE UNIQUE INDEX ix_device_codes_user_code ON identity.device_codes (user_code);
                """);

            // 内置角色与平台 Scope。ID 与 CardoRoles / CardoScopes 常量保持一致。
            migrationBuilder.Sql(
                """
                INSERT INTO identity.roles (id, name, normalized_name, description, is_builtin, created_at, updated_at)
                VALUES
                    ('11111111-1111-4111-8111-111111111111', 'platform-admin', 'PLATFORM-ADMIN',
                     '平台管理员，拥有全部权限', true, now(), now()),
                    ('22222222-2222-4222-8222-222222222222', 'platform-viewer', 'PLATFORM-VIEWER',
                     '只读管理员，可查看但不能修改', true, now(), now())
                ON CONFLICT (normalized_name) DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT '11111111-1111-4111-8111-111111111111'::uuid, p
                FROM unnest(ARRAY['platform.admin']) AS p
                ON CONFLICT DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT '22222222-2222-4222-8222-222222222222'::uuid, p
                FROM unnest(ARRAY[
                    'platform.read',
                    'platform.settings.read',
                    'users.read',
                    'groups.read',
                    'sessions.read',
                    'clients.read',
                    'resources.read',
                    'roles.read',
                    'signing_keys.read',
                    'audit.read',
                    'gateway.read'
                ]) AS p
                ON CONFLICT DO NOTHING;

                INSERT INTO oidc.scopes
                    (id, name, resource_id, display_name, description, is_builtin, created_at, updated_at)
                VALUES
                    ('33333333-3333-4333-8333-333333333331', 'openid', NULL,
                     '登录身份', '请求 ID Token 和稳定的用户标识。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333332', 'profile', NULL,
                     '基本资料', '显示名称、登录名和资料更新时间。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333333', 'email', NULL,
                     '邮箱', '邮箱地址和验证状态。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333334', 'groups', NULL,
                     '用户组', '用户所属的用户组名称。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333335', 'offline_access', NULL,
                     '离线访问', '允许应用在用户不活跃时使用刷新令牌。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333336', 'profile:write', NULL,
                     '资料写入', '修改用户自己的显示名称。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333337', 'cardo.panel', NULL,
                     '控制面板', '允许首方面板以用户身份调用身份管理与账户 API。', true, now(), now())
                ON CONFLICT (name) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TABLE IF EXISTS identity.device_codes;
                DROP TABLE IF EXISTS identity.refresh_tokens;
                DROP TABLE IF EXISTS identity.access_tokens;
                DROP TABLE IF EXISTS identity.authorization_codes;
                DROP TABLE IF EXISTS identity.authorization_requests;
                DROP TABLE IF EXISTS identity.sessions;
                """);

            migrationBuilder.DropTable(
                name: "audit_events",
                schema: "idp");

            migrationBuilder.DropTable(
                name: "client_allowed_resources",
                schema: "oidc");

            migrationBuilder.DropTable(
                name: "client_allowed_scopes",
                schema: "oidc");

            migrationBuilder.DropTable(
                name: "client_redirect_uris",
                schema: "oidc");

            migrationBuilder.DropTable(
                name: "client_secrets",
                schema: "oidc");

            migrationBuilder.DropTable(
                name: "consents",
                schema: "oidc");

            migrationBuilder.DropTable(
                name: "credentials",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "group_members",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "login_challenges",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "mfa_recovery_codes",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "one_time_tokens",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "passkeys",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "role_assignments",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "role_permissions",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "settings",
                schema: "idp");

            migrationBuilder.DropTable(
                name: "signing_keys",
                schema: "oidc");

            migrationBuilder.DropTable(
                name: "scopes",
                schema: "oidc");

            migrationBuilder.DropTable(
                name: "clients",
                schema: "oidc");

            migrationBuilder.DropTable(
                name: "user_groups",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "users",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "roles",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "resources",
                schema: "oidc");
        }
    }
}
