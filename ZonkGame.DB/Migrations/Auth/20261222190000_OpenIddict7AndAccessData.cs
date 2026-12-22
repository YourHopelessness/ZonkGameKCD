using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ZonkGame.DB.Migrations.Auth
{
    /// <summary>
    /// Updates the token table for OpenIddict 7 and adds what the services expect in a new database:
    /// the view of permissions, the administrator permission and the default role
    /// </summary>
    public partial class OpenIddict7AndAccessData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Type",
                table: "OpenIddictTokens",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50,
                oldNullable: true);

            // The same text is in Views/resource_permission_view.sql
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE VIEW resource_permission_view AS
                SELECT DISTINCT
                    ar.id AS api_resource_id,
                    ar.api_name,
                    ar.route,
                    ar.http_method,
                    p.id AS permission_id,
                    p.name AS permission_name,
                    r.id AS role_id,
                    r."Name" AS role_name,
                    arp.id IS NOT NULL AS is_checked
                FROM api_resource ar
                CROSS JOIN permission p
                LEFT JOIN api_resource_permission arp ON arp.permission_id = p.id AND arp.api_resource_id = ar.id
                LEFT JOIN role_permission rp ON rp.permission_id = p.id
                LEFT JOIN role r ON r.id = rp.role_id;
                """);

            // The name comes from AdminConfiguration.AdminPermissionName
            migrationBuilder.Sql(
                """
                INSERT INTO permission (id, name, description)
                SELECT gen_random_uuid(), 'Admin', 'Full access'
                WHERE NOT EXISTS (SELECT 1 FROM permission WHERE name = 'Admin');
                """);

            // The name comes from AuthConfiguration.DefaultRoleName
            migrationBuilder.Sql(
                """
                INSERT INTO role (id, "Name", "NormalizedName", description)
                SELECT gen_random_uuid(), 'Player', 'PLAYER', 'Default role of a new user'
                WHERE NOT EXISTS (SELECT 1 FROM role WHERE "Name" = 'Player');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The permission and the role stay: they may already be in use
            migrationBuilder.Sql("DROP VIEW IF EXISTS resource_permission_view;");

            migrationBuilder.AlterColumn<string>(
                name: "Type",
                table: "OpenIddictTokens",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(150)",
                oldMaxLength: 150,
                oldNullable: true);
        }
    }
}
