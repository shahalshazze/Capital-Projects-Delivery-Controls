using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CapitalProjects.Web.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class P01_PortfolioScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AccessGrants_Scope",
                table: "AccessGrants");

            migrationBuilder.AddColumn<Guid>(
                name: "PortfolioId",
                table: "AccessGrants",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccessGrants_TenantId_PortfolioId",
                table: "AccessGrants",
                columns: new[] { "TenantId", "PortfolioId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_AccessGrants_Scope",
                table: "AccessGrants",
                sql: "(\"ScopeType\" = 'Tenant' AND \"PortfolioId\" IS NULL AND \"ProjectId\" IS NULL AND \"PackageId\" IS NULL) OR (\"ScopeType\" = 'Portfolio' AND \"PortfolioId\" IS NOT NULL AND \"ProjectId\" IS NULL AND \"PackageId\" IS NULL) OR (\"ScopeType\" = 'Project' AND \"PortfolioId\" IS NULL AND \"ProjectId\" IS NOT NULL AND \"PackageId\" IS NULL) OR (\"ScopeType\" = 'Package' AND \"PortfolioId\" IS NULL AND \"ProjectId\" IS NOT NULL AND \"PackageId\" IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_AccessGrants_Portfolios_TenantId_PortfolioId",
                table: "AccessGrants",
                columns: new[] { "TenantId", "PortfolioId" },
                principalTable: "Portfolios",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AccessGrants_Portfolios_TenantId_PortfolioId",
                table: "AccessGrants");

            migrationBuilder.DropIndex(
                name: "IX_AccessGrants_TenantId_PortfolioId",
                table: "AccessGrants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AccessGrants_Scope",
                table: "AccessGrants");

            migrationBuilder.DropColumn(
                name: "PortfolioId",
                table: "AccessGrants");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AccessGrants_Scope",
                table: "AccessGrants",
                sql: "(\"ScopeType\" = 'Tenant' AND \"ProjectId\" IS NULL AND \"PackageId\" IS NULL) OR (\"ScopeType\" = 'Project' AND \"ProjectId\" IS NOT NULL AND \"PackageId\" IS NULL) OR (\"ScopeType\" = 'Package' AND \"ProjectId\" IS NOT NULL AND \"PackageId\" IS NOT NULL)");
        }
    }
}
