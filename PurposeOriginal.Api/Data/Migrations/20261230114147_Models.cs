using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PurposeOriginal.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Models : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "castings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    min_age = table.Column<int>(type: "integer", nullable: true),
                    max_age = table.Column<int>(type: "integer", nullable: true),
                    selected_whatsapp_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_castings", x => x.id);
                    table.CheckConstraint("ck_castings_age_range", "min_age IS NULL OR max_age IS NULL OR max_age >= min_age");
                    table.ForeignKey(
                        name: "fk_castings_events_event_id",
                        column: x => x.event_id,
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stored_files",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stored_files", x => x.id);
                    table.ForeignKey(
                        name: "fk_stored_files_events_event_id",
                        column: x => x.event_id,
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "model_applications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    casting_id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    gender = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    age = table.Column<int>(type: "integer", nullable: false),
                    email = table.Column<string>(type: "citext", maxLength: 254, nullable: false),
                    phone_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    height_cm = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    weight_kg = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    chest_bust_cm = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    waist_cm = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    hips_cm = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    shoulder_width_cm = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    shoe_size = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    top_size = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    bottom_size = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    dress_size = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    submitted_units = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    skin_tone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    hair_colour = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    hair_length = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    willing_to_cut_or_style_hair = table.Column<bool>(type: "boolean", nullable: false),
                    open_to_creative_direction = table.Column<bool>(type: "boolean", nullable: false),
                    has_runway_experience = table.Column<bool>(type: "boolean", nullable: false),
                    years_of_experience = table.Column<int>(type: "integer", nullable: true),
                    brands_worked_with = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    has_professional_training = table.Column<bool>(type: "boolean", nullable: false),
                    comfortable_in_heels = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    comfortable_with_quick_changes = table.Column<bool>(type: "boolean", nullable: false),
                    polaroid_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    headshot_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_body_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    walk_video_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instagram_or_portfolio_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    medical_conditions = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    allergies = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    can_stand_for_long_periods = table.Column<bool>(type: "boolean", nullable: false),
                    info_accurate_confirmed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    rules_agreed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    data_storage_consent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    status_changed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status_changed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_model_applications", x => x.id);
                    table.ForeignKey(
                        name: "fk_model_applications_castings_casting_id",
                        column: x => x.casting_id,
                        principalTable: "castings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_model_applications_stored_files_full_body_file_id",
                        column: x => x.full_body_file_id,
                        principalTable: "stored_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_model_applications_stored_files_headshot_file_id",
                        column: x => x.headshot_file_id,
                        principalTable: "stored_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_model_applications_stored_files_polaroid_file_id",
                        column: x => x.polaroid_file_id,
                        principalTable: "stored_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_model_applications_stored_files_walk_video_file_id",
                        column: x => x.walk_video_file_id,
                        principalTable: "stored_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_castings_event_id",
                table: "castings",
                column: "event_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_model_applications_casting_id_email",
                table: "model_applications",
                columns: new[] { "casting_id", "email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_model_applications_full_body_file_id",
                table: "model_applications",
                column: "full_body_file_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_model_applications_headshot_file_id",
                table: "model_applications",
                column: "headshot_file_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_model_applications_polaroid_file_id",
                table: "model_applications",
                column: "polaroid_file_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_model_applications_walk_video_file_id",
                table: "model_applications",
                column: "walk_video_file_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stored_files_event_id",
                table: "stored_files",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "ix_stored_files_status_created_at",
                table: "stored_files",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_stored_files_storage_key",
                table: "stored_files",
                column: "storage_key",
                unique: true);

            // Every edition has exactly one model call. New editions get theirs when created; this gives one to
            // editions that already exist. (gen_random_uuid gives v4 ids here; the app's own ids are v7. Both are valid.)
            migrationBuilder.Sql("""
                INSERT INTO castings (id, event_id, title, created_at, updated_at)
                SELECT gen_random_uuid(), e.id, left(e.name || ' casting', 200), now(), now()
                FROM events e
                WHERE NOT EXISTS (SELECT 1 FROM castings c WHERE c.event_id = e.id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "model_applications");

            migrationBuilder.DropTable(
                name: "castings");

            migrationBuilder.DropTable(
                name: "stored_files");
        }
    }
}
