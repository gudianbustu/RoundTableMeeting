using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RoundTableMeeting.RoomChat.Repository.Sqlite.Database.Migrations;

[DbContext(typeof(MeetingSceneDbContext))]
[Migration("20261212000000_MessageResponses")]
public sealed class MessageResponses : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "MessageResponses" (
              "Position" INTEGER PRIMARY KEY AUTOINCREMENT,
              "ChangeId" TEXT NOT NULL,
              "Room" TEXT NOT NULL,
              "Generation" TEXT NOT NULL,
              "MessageId" TEXT NOT NULL,
              "Actor" TEXT NOT NULL,
              "OperationId" TEXT NOT NULL,
              "BlockId" TEXT NOT NULL,
              "Value" TEXT NOT NULL,
              "Revision" INTEGER NOT NULL,
              "Delivered" INTEGER NOT NULL
            );
            CREATE UNIQUE INDEX "IX_MessageResponses_ChangeId" ON "MessageResponses" ("ChangeId");
            CREATE UNIQUE INDEX "IX_MessageResponses_Room_Actor_OperationId" ON "MessageResponses" ("Room","Actor","OperationId");
            CREATE UNIQUE INDEX "IX_MessageResponses_MessageId_BlockId_Actor_Revision" ON "MessageResponses" ("MessageId","BlockId","Actor","Revision");
            CREATE INDEX "IX_MessageResponses_Room_Position" ON "MessageResponses" ("Room","Position");
            CREATE INDEX "IX_MessageResponses_Delivered" ON "MessageResponses" ("Delivered");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("MessageResponses");
}
