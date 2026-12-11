using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoundTableMeeting.RoomChat.Repository.Sqlite.Database.Migrations
{
    /// <inheritdoc />
    public partial class InitialMeeting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MeetingDiscussionChanges",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Sequence = table.Column<long>(type: "INTEGER", nullable: false),
                    FreeDiscussion = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingDiscussionChanges", x => x.ID);
                });

            migrationBuilder.CreateTable(
                name: "MeetingDispatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Room = table.Column<Guid>(type: "TEXT", nullable: false),
                    Generation = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Recipient = table.Column<Guid>(type: "TEXT", nullable: true),
                    Epoch = table.Column<long>(type: "INTEGER", nullable: false),
                    Guide = table.Column<string>(type: "TEXT", nullable: false),
                    MemberTaskId = table.Column<Guid>(type: "TEXT", nullable: true),
                    TaskCompleted = table.Column<bool>(type: "INTEGER", nullable: false),
                    DesktopNotification = table.Column<bool>(type: "INTEGER", nullable: false),
                    Optional = table.Column<bool>(type: "INTEGER", nullable: false),
                    Skipped = table.Column<bool>(type: "INTEGER", nullable: false),
                    DiscussionMode = table.Column<string>(type: "TEXT", nullable: true),
                    HandedOff = table.Column<bool>(type: "INTEGER", nullable: false),
                    ReplyId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingDispatches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MeetingMessages",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Sequence = table.Column<long>(type: "INTEGER", nullable: false),
                    AuthorParticipantId = table.Column<Guid>(type: "TEXT", nullable: true),
                    AuthorKind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    AuthorDisplayName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    Content = table.Column<string>(type: "TEXT", nullable: false),
                    ClientSubmissionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Visibility = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false, defaultValue: "public"),
                    RecipientParticipantId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ReplyToMessageId = table.Column<Guid>(type: "TEXT", nullable: true),
                    PayloadFingerprint = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, defaultValue: ""),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    OriginalTextAttachmentId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingMessages", x => x.ID);
                    table.UniqueConstraint("AK_MeetingMessages_ID_MeetingId", x => new { x.ID, x.MeetingId });
                    table.CheckConstraint("CK_MeetingMessages_AuthorKind", "AuthorKind IN ('Human', 'Agent', 'System')");
                    table.CheckConstraint("CK_MeetingMessages_AuthorParticipant", "(AuthorKind = 'System' AND AuthorParticipantId IS NULL) OR (AuthorKind IN ('Human', 'Agent') AND AuthorParticipantId IS NOT NULL)");
                    table.CheckConstraint("CK_MeetingMessages_Sequence", "Sequence BETWEEN 1 AND 9007199254740991");
                });

            migrationBuilder.CreateTable(
                name: "ParticipantMessageCounters",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ParticipantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    HighWatermark = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParticipantMessageCounters", x => x.ID);
                    table.CheckConstraint("CK_MessageCounters_Watermark", "HighWatermark BETWEEN 0 AND 9007199254740991");
                });

            migrationBuilder.CreateTable(
                name: "MeetingAttachments",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessagePosition = table.Column<int>(type: "INTEGER", nullable: true),
                    UploaderParticipantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UploadRequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OriginalName = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                    MediaType = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    StorageKey = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    ContentHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    MessageId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingAttachments", x => x.ID);
                    table.CheckConstraint("CK_Attachments_Size", "SizeBytes >= 0");
                    table.CheckConstraint("CK_Attachments_State", "(State = 'staged' AND MessageId IS NULL) OR (State = 'attached' AND MessageId IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_MeetingAttachments_MeetingMessages_MessageId_MeetingId",
                        columns: x => new { x.MessageId, x.MeetingId },
                        principalTable: "MeetingMessages",
                        principalColumns: new[] { "ID", "MeetingId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MessageMentions",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TargetParticipantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TargetDisplayName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    StartOffset = table.Column<int>(type: "INTEGER", nullable: false),
                    Length = table.Column<int>(type: "INTEGER", nullable: false),
                    IsGroup = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MessageMentions", x => x.ID);
                    table.CheckConstraint("CK_MessageMentions_Range", "StartOffset >= 0 AND Length > 1");
                    table.ForeignKey(
                        name: "FK_MessageMentions_MeetingMessages_MessageId_MeetingId",
                        columns: x => new { x.MessageId, x.MeetingId },
                        principalTable: "MeetingMessages",
                        principalColumns: new[] { "ID", "MeetingId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ParticipantMessageViews",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ParticipantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Sequence = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParticipantMessageViews", x => x.ID);
                    table.CheckConstraint("CK_MessageViews_Sequence", "Sequence BETWEEN 1 AND 9007199254740991");
                    table.ForeignKey(
                        name: "FK_ParticipantMessageViews_MeetingMessages_MessageId_MeetingId",
                        columns: x => new { x.MessageId, x.MeetingId },
                        principalTable: "MeetingMessages",
                        principalColumns: new[] { "ID", "MeetingId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MeetingAttachments_MeetingId_UploaderParticipantId_UploadRequestId",
                table: "MeetingAttachments",
                columns: new[] { "MeetingId", "UploaderParticipantId", "UploadRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeetingAttachments_MessageId_MeetingId",
                table: "MeetingAttachments",
                columns: new[] { "MessageId", "MeetingId" });

            migrationBuilder.CreateIndex(
                name: "IX_MeetingAttachments_StorageKey",
                table: "MeetingAttachments",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeetingDiscussionChanges_MeetingId_Sequence",
                table: "MeetingDiscussionChanges",
                columns: new[] { "MeetingId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeetingDispatches_HandedOff_Recipient",
                table: "MeetingDispatches",
                columns: new[] { "HandedOff", "Recipient" });

            migrationBuilder.CreateIndex(
                name: "IX_MeetingDispatches_ReplyId",
                table: "MeetingDispatches",
                column: "ReplyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeetingMessages_MeetingId_AuthorKind_ClientSubmissionId",
                table: "MeetingMessages",
                columns: new[] { "MeetingId", "AuthorKind", "ClientSubmissionId" },
                unique: true,
                filter: "AuthorKind = 'System'");

            migrationBuilder.CreateIndex(
                name: "IX_MeetingMessages_MeetingId_AuthorParticipantId_ClientSubmissionId",
                table: "MeetingMessages",
                columns: new[] { "MeetingId", "AuthorParticipantId", "ClientSubmissionId" },
                unique: true,
                filter: "AuthorParticipantId IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MeetingMessages_MeetingId_Sequence",
                table: "MeetingMessages",
                columns: new[] { "MeetingId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeetingMessages_RecipientParticipantId_MeetingId",
                table: "MeetingMessages",
                columns: new[] { "RecipientParticipantId", "MeetingId" });

            migrationBuilder.CreateIndex(
                name: "IX_MeetingMessages_ReplyToMessageId_MeetingId",
                table: "MeetingMessages",
                columns: new[] { "ReplyToMessageId", "MeetingId" });

            migrationBuilder.CreateIndex(
                name: "IX_MessageMentions_MessageId_MeetingId_StartOffset_TargetParticipantId",
                table: "MessageMentions",
                columns: new[] { "MessageId", "MeetingId", "StartOffset", "TargetParticipantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParticipantMessageCounters_ParticipantId",
                table: "ParticipantMessageCounters",
                column: "ParticipantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParticipantMessageViews_MessageId_MeetingId",
                table: "ParticipantMessageViews",
                columns: new[] { "MessageId", "MeetingId" });

            migrationBuilder.CreateIndex(
                name: "IX_ParticipantMessageViews_ParticipantId_MessageId",
                table: "ParticipantMessageViews",
                columns: new[] { "ParticipantId", "MessageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParticipantMessageViews_ParticipantId_Sequence",
                table: "ParticipantMessageViews",
                columns: new[] { "ParticipantId", "Sequence" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeetingAttachments");

            migrationBuilder.DropTable(
                name: "MeetingDiscussionChanges");

            migrationBuilder.DropTable(
                name: "MeetingDispatches");

            migrationBuilder.DropTable(
                name: "MessageMentions");

            migrationBuilder.DropTable(
                name: "ParticipantMessageCounters");

            migrationBuilder.DropTable(
                name: "ParticipantMessageViews");

            migrationBuilder.DropTable(
                name: "MeetingMessages");
        }
    }
}
