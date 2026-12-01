using BadmintonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BadmintonStores.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261127075400_AddVnPayRefundTracking")]
public partial class AddVnPayRefundTracking : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "RefundRequestId",
            table: "payments",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "RefundTransactionId",
            table: "payments",
            type: "nvarchar(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "VnPayTransactionDate",
            table: "payments",
            type: "nvarchar(14)",
            maxLength: 14,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "RefundRequestId",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "RefundTransactionId",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "VnPayTransactionDate",
            table: "payments");
    }
}
