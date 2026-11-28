using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase4PluginPackagesAndAgentsAndStreamProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_plugin_packs_status",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.AddColumn<Guid>(
                name: "current_version_id",
                schema: "control",
                table: "plugin_packs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deleted_at",
                schema: "control",
                table: "plugin_packs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "plugin_installations_enabled",
                schema: "control",
                table: "gateway_deployments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "agent_ca",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    certificate_pem = table.Column<string>(type: "text", nullable: false),
                    private_key_ciphertext = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    rotated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_ca", x => x.id);
                    table.CheckConstraint("ck_agent_ca_singleton", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "agent_enrollment_tokens",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_enrollment_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_agent_enrollment_tokens_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gateway_agents",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    agent_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    os = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    arch = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    capabilities = table.Column<string>(type: "jsonb", nullable: false),
                    certificate_serial = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    certificate_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    previous_certificate_serial = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    previous_certificate_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    enrolled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gateway_agents", x => x.id);
                    table.CheckConstraint("ck_gateway_agents_status", "status IN ('active', 'revoked')");
                    table.ForeignKey(
                        name: "fk_gateway_agents_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "plugin_pack_versions",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pack_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    manifest = table.Column<string>(type: "jsonb", nullable: false),
                    archive_ciphertext = table.Column<byte[]>(type: "bytea", nullable: true),
                    archive_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    archive_size = table.Column<long>(type: "bigint", nullable: true),
                    signature = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    signing_key_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    signature_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    uploaded_by = table.Column<Guid>(type: "uuid", nullable: true),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plugin_pack_versions", x => x.id);
                    table.CheckConstraint("ck_plugin_pack_versions_signature_status", "signature_status IN ('unsigned', 'valid')");
                    table.CheckConstraint("ck_plugin_pack_versions_status", "status IN ('uploaded', 'approved', 'revoked')");
                    table.ForeignKey(
                        name: "fk_plugin_pack_versions_plugin_packs_pack_id",
                        column: x => x.pack_id,
                        principalSchema: "control",
                        principalTable: "plugin_packs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "plugin_signing_keys",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    algorithm = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    public_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    disabled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plugin_signing_keys", x => x.id);
                    table.CheckConstraint("ck_plugin_signing_keys_algorithm", "algorithm = 'ed25519'");
                });

            migrationBuilder.CreateTable(
                name: "stream_profiles",
                schema: "gateway",
                columns: table => new
                {
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    listeners = table.Column<string>(type: "jsonb", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    applied_revision = table.Column<int>(type: "integer", nullable: true),
                    applied_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stream_profiles", x => x.deployment_id);
                    table.CheckConstraint("ck_gateway_stream_profiles_status", "status IN ('draft', 'applying', 'applied', 'drift', 'failed', 'inconsistent')");
                    table.ForeignKey(
                        name: "fk_stream_profiles_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "plugin_installations",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plugin_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    pack_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    previous_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    operation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plugin_installations", x => x.id);
                    table.CheckConstraint("ck_plugin_installations_operation", "operation IN ('install', 'uninstall', 'rollback', 'verify')");
                    table.CheckConstraint("ck_plugin_installations_status", "status IN ('pending', 'running', 'installed', 'failed', 'rolling_back', 'rolled_back', 'removed', 'inconsistent')");
                    table.ForeignKey(
                        name: "fk_plugin_installations_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_plugin_installations_gateway_plugin_pack_versions_previous_",
                        column: x => x.previous_version_id,
                        principalSchema: "control",
                        principalTable: "plugin_pack_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_plugin_installations_gateway_plugin_pack_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "control",
                        principalTable: "plugin_pack_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_plugin_installations_gateway_plugin_packs_pack_id",
                        column: x => x.pack_id,
                        principalSchema: "control",
                        principalTable: "plugin_packs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "agent_commands",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    result = table.Column<string>(type: "jsonb", nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_commands", x => x.id);
                    table.CheckConstraint("ck_agent_commands_status", "status IN ('queued', 'claimed', 'succeeded', 'failed', 'timed_out', 'canceled')");
                    table.ForeignKey(
                        name: "fk_agent_commands_gateway_agents_agent_id",
                        column: x => x.agent_id,
                        principalSchema: "gateway",
                        principalTable: "gateway_agents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_agent_commands_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_agent_commands_gateway_plugin_installations_installation_id",
                        column: x => x.installation_id,
                        principalSchema: "gateway",
                        principalTable: "plugin_installations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "plugin_installation_steps",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    installation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    command_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stage = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    detail = table.Column<string>(type: "jsonb", nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plugin_installation_steps", x => x.id);
                    table.CheckConstraint("ck_plugin_installation_steps_status", "status IN ('pending', 'running', 'succeeded', 'failed', 'skipped')");
                    table.ForeignKey(
                        name: "fk_plugin_installation_steps_gateway_agents_agent_id",
                        column: x => x.agent_id,
                        principalSchema: "gateway",
                        principalTable: "gateway_agents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_plugin_installation_steps_plugin_installations_installation",
                        column: x => x.installation_id,
                        principalSchema: "gateway",
                        principalTable: "plugin_installations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_plugin_packs_current_version_id",
                schema: "control",
                table: "plugin_packs",
                column: "current_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_packs_status_deleted_at",
                schema: "control",
                table: "plugin_packs",
                columns: new[] { "status", "deleted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_commands_agent_id_status",
                schema: "gateway",
                table: "agent_commands",
                columns: new[] { "agent_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_commands_deployment_id_kind_created_at",
                schema: "gateway",
                table: "agent_commands",
                columns: new[] { "deployment_id", "kind", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_commands_installation_id",
                schema: "gateway",
                table: "agent_commands",
                column: "installation_id");

            migrationBuilder.CreateIndex(
                name: "ix_agent_commands_status_lease_until",
                schema: "gateway",
                table: "agent_commands",
                columns: new[] { "status", "lease_until" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_enrollment_tokens_deployment_id",
                schema: "gateway",
                table: "agent_enrollment_tokens",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_agent_enrollment_tokens_expires_at",
                schema: "gateway",
                table: "agent_enrollment_tokens",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_agent_enrollment_tokens_token_hash",
                schema: "gateway",
                table: "agent_enrollment_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gateway_agents_deployment_id_name",
                schema: "gateway",
                table: "gateway_agents",
                columns: new[] { "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gateway_agents_deployment_id_status",
                schema: "gateway",
                table: "gateway_agents",
                columns: new[] { "deployment_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_gateway_agents_last_seen_at",
                schema: "gateway",
                table: "gateway_agents",
                column: "last_seen_at");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_installation_steps_agent_id",
                schema: "gateway",
                table: "plugin_installation_steps",
                column: "agent_id");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_installation_steps_installation_id_created_at",
                schema: "gateway",
                table: "plugin_installation_steps",
                columns: new[] { "installation_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_plugin_installations_deployment_id_plugin_name_requested_at",
                schema: "gateway",
                table: "plugin_installations",
                columns: new[] { "deployment_id", "plugin_name", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_plugin_installations_pack_id",
                schema: "gateway",
                table: "plugin_installations",
                column: "pack_id");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_installations_previous_version_id",
                schema: "gateway",
                table: "plugin_installations",
                column: "previous_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_installations_status_requested_at",
                schema: "gateway",
                table: "plugin_installations",
                columns: new[] { "status", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_plugin_installations_version_id",
                schema: "gateway",
                table: "plugin_installations",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_pack_versions_pack_id_version",
                schema: "control",
                table: "plugin_pack_versions",
                columns: new[] { "pack_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_plugin_pack_versions_status",
                schema: "control",
                table: "plugin_pack_versions",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_pack_versions_uploaded_at",
                schema: "control",
                table: "plugin_pack_versions",
                column: "uploaded_at");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_signing_keys_enabled",
                schema: "control",
                table: "plugin_signing_keys",
                column: "enabled");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_signing_keys_key_id",
                schema: "control",
                table: "plugin_signing_keys",
                column: "key_id",
                unique: true);

            migrationBuilder.Sql("""
                INSERT INTO control.plugin_pack_versions
                    (id, pack_id, version, manifest, archive_ciphertext, archive_sha256, archive_size,
                     signature, signing_key_id, signature_status, status,
                     uploaded_by, uploaded_at, approved_by, approved_at, created_at, updated_at)
                SELECT
                    gen_random_uuid(), p.id, p.version,
                    jsonb_build_object(
                        'name', p.name,
                        'version', p.version,
                        'displayName', p.display_name,
                        'category', p.category,
                        'description', p.description,
                        'apisixVersionRange', p.version_range,
                        'positions', to_jsonb(p.positions),
                        'encryptFields', to_jsonb(p.encrypt_fields),
                        'docsUrl', p.docs_url,
                        'schema', p.schema,
                        'metadataSchema', p.metadata_schema,
                        'uiSchema', p.ui_schema,
                        'files', '[]'::jsonb,
                        'signature', NULL
                    ),
                    NULL, NULL, NULL, NULL, NULL, 'unsigned', 'approved',
                    p.created_by, p.updated_at, p.created_by, p.updated_at, p.created_at, p.updated_at
                FROM control.plugin_packs p;

                UPDATE control.plugin_packs p
                SET current_version_id = v.id
                FROM control.plugin_pack_versions v
                WHERE v.pack_id = p.id;
                """);

            migrationBuilder.DropColumn(
                name: "encrypt_fields",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropColumn(
                name: "metadata_schema",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropColumn(
                name: "positions",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropColumn(
                name: "schema",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropColumn(
                name: "ui_schema",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropColumn(
                name: "version_range",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.AddForeignKey(
                name: "fk_plugin_packs_gateway_plugin_pack_versions_current_version_id",
                schema: "control",
                table: "plugin_packs",
                column: "current_version_id",
                principalSchema: "control",
                principalTable: "plugin_pack_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_plugin_packs_gateway_plugin_pack_versions_current_version_id",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.AddColumn<List<string>>(
                name: "encrypt_fields",
                schema: "control",
                table: "plugin_packs",
                type: "text[]",
                nullable: false,
                defaultValue: new List<string>());

            migrationBuilder.AddColumn<string>(
                name: "metadata_schema",
                schema: "control",
                table: "plugin_packs",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "positions",
                schema: "control",
                table: "plugin_packs",
                type: "text[]",
                nullable: false,
                defaultValue: new List<string>());

            migrationBuilder.AddColumn<string>(
                name: "schema",
                schema: "control",
                table: "plugin_packs",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.AddColumn<string>(
                name: "ui_schema",
                schema: "control",
                table: "plugin_packs",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "version",
                schema: "control",
                table: "plugin_packs",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "version_range",
                schema: "control",
                table: "plugin_packs",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE control.plugin_packs p
                SET version = COALESCE(v.version, ''),
                    schema = COALESCE(v.manifest->'schema', '{}'::jsonb),
                    metadata_schema = v.manifest->'metadataSchema',
                    ui_schema = v.manifest->'uiSchema',
                    positions = COALESCE(ARRAY(SELECT jsonb_array_elements_text(v.manifest->'positions')), '{}'),
                    encrypt_fields = COALESCE(ARRAY(SELECT jsonb_array_elements_text(v.manifest->'encryptFields')), '{}'),
                    version_range = v.manifest->>'apisixVersionRange'
                FROM control.plugin_pack_versions v
                WHERE p.current_version_id = v.id;
                """);

            migrationBuilder.DropTable(
                name: "agent_commands",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "plugin_installation_steps",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "plugin_installations",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "agent_enrollment_tokens",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "gateway_agents",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "stream_profiles",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "plugin_signing_keys",
                schema: "control");

            migrationBuilder.DropIndex(
                name: "ix_plugin_packs_current_version_id",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropIndex(
                name: "ix_plugin_packs_status_deleted_at",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropColumn(
                name: "current_version_id",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                schema: "control",
                table: "plugin_packs");

            migrationBuilder.DropColumn(
                name: "plugin_installations_enabled",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropTable(
                name: "plugin_pack_versions",
                schema: "control");

            migrationBuilder.DropTable(
                name: "agent_ca",
                schema: "control");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_packs_status",
                schema: "control",
                table: "plugin_packs",
                column: "status");
        }
    }
}
