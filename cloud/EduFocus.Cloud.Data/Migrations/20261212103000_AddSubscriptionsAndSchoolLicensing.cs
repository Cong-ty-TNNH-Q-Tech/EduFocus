using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.Cloud.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionsAndSchoolLicensing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SubscriptionPlans",
                columns: table => new
                {
                    Code = table.Column<string>(type: "TEXT", maxLength: 48, nullable: false),
                    DisplayNameVi = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    DisplayNameEn = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    BillingCycle = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    PriceVnd = table.Column<long>(type: "INTEGER", nullable: false),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                    MaxDesktopDevices = table.Column<int>(type: "INTEGER", nullable: false),
                    MaxMobileDevices = table.Column<int>(type: "INTEGER", nullable: false),
                    EntitlementsJson = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    IsInstitutional = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionPlans", x => x.Code);
                    table.CheckConstraint("CK_SubscriptionPlans_PriceAndLimits", "\"PriceVnd\" >= 0 AND \"MaxDesktopDevices\" >= 1 AND \"MaxMobileDevices\" >= 1");
                });

            migrationBuilder.CreateTable(
                name: "SchoolOrganizations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SchoolCode = table.Column<string>(type: "TEXT", maxLength: 48, nullable: false),
                    SchoolName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Province = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    ContactEmail = table.Column<string>(type: "TEXT", maxLength: 160, nullable: true),
                    PlanCode = table.Column<string>(type: "TEXT", maxLength: 48, nullable: false),
                    TotalPurchasedSeats = table.Column<int>(type: "INTEGER", nullable: false),
                    ActivatedSeatsCount = table.Column<int>(type: "INTEGER", nullable: false),
                    ContractStartsAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ContractExpiresAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    AllowLiveSnapshotFeature = table.Column<bool>(type: "INTEGER", nullable: false),
                    AdminApiKeyHash = table.Column<string>(type: "char(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolOrganizations", x => x.Id);
                    table.CheckConstraint("CK_SchoolOrganizations_Seats", "\"TotalPurchasedSeats\" >= 1 AND \"ActivatedSeatsCount\" >= 0 AND \"ActivatedSeatsCount\" <= \"TotalPurchasedSeats\"");
                    table.CheckConstraint("CK_SchoolOrganizations_Status", "\"Status\" IN ('Active', 'Suspended', 'Expired')");
                });

            migrationBuilder.CreateTable(
                name: "PaymentTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FamilyId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Provider = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    ProviderTransactionId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    OrderCode = table.Column<long>(type: "INTEGER", nullable: false),
                    PlanCode = table.Column<string>(type: "TEXT", maxLength: 48, nullable: false),
                    AmountVnd = table.Column<long>(type: "INTEGER", nullable: false),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    PaidAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ExpiresAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    RawWebhookHashSha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentTransactions", x => x.Id);
                    table.CheckConstraint("CK_PaymentTransactions_Amount", "\"AmountVnd\" >= 0 AND \"OrderCode\" > 0");
                    table.CheckConstraint("CK_PaymentTransactions_Provider", "\"Provider\" IN ('PayOs', 'GooglePlay', 'Sandbox')");
                    table.CheckConstraint("CK_PaymentTransactions_Status", "\"Status\" IN ('Pending', 'Paid', 'Failed', 'Refunded')");
                    table.ForeignKey(
                        name: "FK_PaymentTransactions_Families_FamilyId",
                        column: x => x.FamilyId,
                        principalTable: "Families",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "SchoolVouchers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SchoolOrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    BatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                    VoucherCode = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    VoucherCodeHash = table.Column<string>(type: "char(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ClassLabel = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    MaxRedemptions = table.Column<int>(type: "INTEGER", nullable: false),
                    RedeemedCount = table.Column<int>(type: "INTEGER", nullable: false),
                    RedeemExpiresAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    RevokedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolVouchers", x => x.Id);
                    table.CheckConstraint("CK_SchoolVouchers_Counts", "\"MaxRedemptions\" >= 1 AND \"RedeemedCount\" >= 0 AND \"RedeemedCount\" <= \"MaxRedemptions\"");
                    table.CheckConstraint("CK_SchoolVouchers_Kind", "\"Kind\" IN ('SingleUse', 'ClassPool')");
                    table.ForeignKey(
                        name: "FK_SchoolVouchers_SchoolOrganizations_SchoolOrganizationId",
                        column: x => x.SchoolOrganizationId,
                        principalTable: "SchoolOrganizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SchoolSeatAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SchoolOrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SchoolVoucherId = table.Column<Guid>(type: "TEXT", nullable: false),
                    FamilyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ClassLabel = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    AllocatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ExpiresAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolSeatAllocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SchoolSeatAllocations_Families_FamilyId",
                        column: x => x.FamilyId,
                        principalTable: "Families",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SchoolSeatAllocations_SchoolOrganizations_SchoolOrganizationId",
                        column: x => x.SchoolOrganizationId,
                        principalTable: "SchoolOrganizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SchoolSeatAllocations_SchoolVouchers_SchoolVoucherId",
                        column: x => x.SchoolVoucherId,
                        principalTable: "SchoolVouchers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FamilySubscriptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FamilyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlanCode = table.Column<string>(type: "TEXT", maxLength: 48, nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    StartedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    CurrentPeriodEndUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    GraceUntilUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ExternalSubscriptionRef = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    SchoolSeatAllocationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FamilySubscriptions", x => x.Id);
                    table.CheckConstraint("CK_FamilySubscriptions_Source", "\"Source\" IN ('Trial', 'VietQrPayOs', 'GooglePlay', 'SchoolVoucher', 'ManualGrant')");
                    table.CheckConstraint("CK_FamilySubscriptions_Status", "\"Status\" IN ('Trialing', 'Active', 'PastDue', 'GracePeriod', 'Expired', 'Cancelled')");
                    table.ForeignKey(
                        name: "FK_FamilySubscriptions_Families_FamilyId",
                        column: x => x.FamilyId,
                        principalTable: "Families",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FamilySubscriptions_SchoolSeatAllocations_SchoolSeatAllocationId",
                        column: x => x.SchoolSeatAllocationId,
                        principalTable: "SchoolSeatAllocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_FamilySubscriptions_SubscriptionPlans_PlanCode",
                        column: x => x.PlanCode,
                        principalTable: "SubscriptionPlans",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_FamilySubscriptions_FamilyId",
                table: "FamilySubscriptions",
                column: "FamilyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FamilySubscriptions_PlanCode",
                table: "FamilySubscriptions",
                column: "PlanCode");

            migrationBuilder.CreateIndex(
                name: "IX_FamilySubscriptions_SchoolSeatAllocationId",
                table: "FamilySubscriptions",
                column: "SchoolSeatAllocationId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_FamilyId",
                table: "PaymentTransactions",
                column: "FamilyId");

            migrationBuilder.CreateIndex(
                name: "UX_PaymentTransactions_OrderCode",
                table: "PaymentTransactions",
                column: "OrderCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_PaymentTransactions_Provider_TxId",
                table: "PaymentTransactions",
                columns: new[] { "Provider", "ProviderTransactionId" },
                unique: true,
                filter: "\"ProviderTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_SchoolOrganizations_AdminApiKeyHash",
                table: "SchoolOrganizations",
                column: "AdminApiKeyHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_SchoolOrganizations_SchoolCode",
                table: "SchoolOrganizations",
                column: "SchoolCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SchoolSeatAllocations_FamilyId",
                table: "SchoolSeatAllocations",
                column: "FamilyId");

            migrationBuilder.CreateIndex(
                name: "IX_SchoolSeatAllocations_SchoolVoucherId",
                table: "SchoolSeatAllocations",
                column: "SchoolVoucherId");

            migrationBuilder.CreateIndex(
                name: "UX_SchoolSeatAllocations_School_Family",
                table: "SchoolSeatAllocations",
                columns: new[] { "SchoolOrganizationId", "FamilyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SchoolVouchers_Org_Batch",
                table: "SchoolVouchers",
                columns: new[] { "SchoolOrganizationId", "BatchId" });

            migrationBuilder.CreateIndex(
                name: "UX_SchoolVouchers_CodeHash",
                table: "SchoolVouchers",
                column: "VoucherCodeHash",
                unique: true);

            migrationBuilder.Sql(
                """
                INSERT INTO "SubscriptionPlans"
                    ("Code", "DisplayNameVi", "DisplayNameEn", "BillingCycle", "PriceVnd", "Currency", "MaxDesktopDevices", "MaxMobileDevices", "EntitlementsJson", "IsInstitutional", "IsActive", "SortOrder")
                VALUES
                    ('b2c_family_monthly', 'Gói Gia đình Tháng', 'Family Monthly Plan', 'monthly', 49000, 'VND', 3, 3, '["mobile_app_access","remote_control","advanced_attention_ai","live_snapshot","extended_reports"]', 0, 1, 1),
                    ('b2c_family_yearly', 'Gói Gia đình Năm (Tiết kiệm 30%)', 'Family Yearly Plan', 'yearly', 399000, 'VND', 3, 3, '["mobile_app_access","remote_control","advanced_attention_ai","live_snapshot","extended_reports"]', 0, 1, 2),
                    ('b2b_school_standard', 'Gói Tập thể Nhà trường', 'School Institutional Seat Plan', 'academic_year', 0, 'VND', 2, 2, '["mobile_app_access","remote_control","advanced_attention_ai","live_snapshot","extended_reports"]', 1, 1, 3);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "FamilySubscriptions");
            migrationBuilder.DropTable(name: "SchoolSeatAllocations");
            migrationBuilder.DropTable(name: "SchoolVouchers");
            migrationBuilder.DropTable(name: "PaymentTransactions");
            migrationBuilder.DropTable(name: "SchoolOrganizations");
            migrationBuilder.DropTable(name: "SubscriptionPlans");
        }
    }
}
