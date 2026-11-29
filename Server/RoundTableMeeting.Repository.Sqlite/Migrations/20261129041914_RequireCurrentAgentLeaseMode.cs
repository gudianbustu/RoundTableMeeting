using Microsoft.EntityFrameworkCore.Migrations;

namespace RoundTableMeeting.Repository.Sqlite.Migrations;

/// <summary>迁移数据库以支持要求当前Agent租约模式。</summary>
public partial class RequireCurrentAgentLeaseMode : Migration
{
    /// <inheritdoc/>
    protected override void Up(MigrationBuilder migrationBuilder) => Rebuild(migrationBuilder, current: true);

    /// <inheritdoc/>
    protected override void Down(MigrationBuilder migrationBuilder) => Rebuild(migrationBuilder, current: false);

    private static void Rebuild(MigrationBuilder migrationBuilder, bool current)
    {
        var mode = current ? "explicit_ack_v1" : "legacy_v1";
        var cursorModeCheck = current
            ? "RequiredReliabilityMode = 'explicit_ack_v1'"
            : "RequiredReliabilityMode IN ('legacy_v1', 'explicit_ack_v1')";
        const string leaseCheck = "(ReliabilityMode = 'explicit_ack_v1' AND RecoveryKeyHash IS NOT NULL AND length(RecoveryKeyHash) = 64 AND RecoveryKeyHash NOT GLOB '*[^0-9A-Fa-f]*' AND (State != 'Connected' OR LeaseExpiresAtUtc IS NOT NULL))";
        var connectionModeCheck = current ? leaseCheck
            : "(ReliabilityMode = 'legacy_v1' AND RecoveryKeyHash IS NULL AND LeaseExpiresAtUtc IS NULL) OR " + leaseCheck;

        // SQLite rebuilds both tables. Preserve the ownership triggers introduced by the SQL migrations.
        migrationBuilder.Sql("PRAGMA foreign_keys = OFF;", suppressTransaction: true);
        migrationBuilder.Sql($"""
DROP TRIGGER "agent_attempt_owner_insert";

DROP TRIGGER "agent_attempt_owner_update";

DROP TRIGGER "agent_connection_owner_update";

DROP TRIGGER "agent_task_owner_update";

CREATE TABLE "new_AgentConnectionSessions" (
    "ID" TEXT NOT NULL CONSTRAINT "PK_AgentConnectionSessions" PRIMARY KEY,
    "BindingVersion" INTEGER NOT NULL DEFAULT 1,
    "ConnectedAtUtc" TEXT NOT NULL,
    "ConnectionGeneration" INTEGER NOT NULL DEFAULT 1,
    "CreatedAtUtc" TEXT NOT NULL,
    "DeclaredContextCharacterLimit" INTEGER NOT NULL,
    "DisconnectReason" TEXT NULL,
    "DisconnectedAtUtc" TEXT NULL,
    "LastActivityAtUtc" TEXT NOT NULL,
    "LeaseExpiresAtUtc" TEXT NULL,
    "McpTransportBinding" TEXT NOT NULL,
    "MeetingId" TEXT NOT NULL,
    "ParticipantId" TEXT NOT NULL,
    "RecoveryKeyHash" TEXT NULL,
    "ReliabilityMode" TEXT NOT NULL DEFAULT '{mode}',
    "State" TEXT NOT NULL,
    "SupersededByConnectionId" TEXT NULL,
    "Transport" TEXT NOT NULL,
    CONSTRAINT "AK_AgentConnectionSessions_ID_MeetingId" UNIQUE ("ID", "MeetingId"),
    CONSTRAINT "AK_AgentConnectionSessions_ID_MeetingId_ParticipantId" UNIQUE ("ID", "MeetingId", "ParticipantId"),
    CONSTRAINT "AK_AgentConnectionSessions_ID_MeetingId_ParticipantId_ConnectionGeneration" UNIQUE ("ID", "MeetingId", "ParticipantId", "ConnectionGeneration"),
    CONSTRAINT "CK_AgentConnections_Mode" CHECK ({connectionModeCheck}),
    CONSTRAINT "CK_AgentConnections_Replacement" CHECK (SupersededByConnectionId IS NULL OR (State = 'Superseded' AND SupersededByConnectionId != ID)),
    CONSTRAINT "CK_AgentConnections_Versions" CHECK (ConnectionGeneration BETWEEN 1 AND 9007199254740991 AND BindingVersion BETWEEN 1 AND 9007199254740991),
    CONSTRAINT "CK_AgentConnectionSessions_CharacterLimit" CHECK (DeclaredContextCharacterLimit > 0),
    CONSTRAINT "CK_AgentConnectionSessions_State" CHECK (State IN ('Connected', 'Disconnected', 'Activating', 'Superseded')),
    CONSTRAINT "CK_AgentConnectionSessions_StateTimes" CHECK ((State IN ('Connected', 'Activating') AND DisconnectedAtUtc IS NULL) OR (State IN ('Disconnected', 'Superseded') AND DisconnectedAtUtc IS NOT NULL)),
    CONSTRAINT "FK_AgentConnectionSessions_AgentConnectionSessions_SupersededByConnectionId_MeetingId_ParticipantId" FOREIGN KEY ("SupersededByConnectionId", "MeetingId", "ParticipantId") REFERENCES "AgentConnectionSessions" ("ID", "MeetingId", "ParticipantId") ON DELETE RESTRICT,
    CONSTRAINT "FK_AgentConnectionSessions_MeetingParticipants_ParticipantId_MeetingId" FOREIGN KEY ("ParticipantId", "MeetingId") REFERENCES "MeetingParticipants" ("ID", "MeetingId") ON DELETE RESTRICT,
    CONSTRAINT "FK_AgentConnectionSessions_Meetings_MeetingId" FOREIGN KEY ("MeetingId") REFERENCES "Meetings" ("ID") ON DELETE RESTRICT
);

INSERT INTO "new_AgentConnectionSessions" ("ID", "BindingVersion", "ConnectedAtUtc", "ConnectionGeneration", "CreatedAtUtc", "DeclaredContextCharacterLimit", "DisconnectReason", "DisconnectedAtUtc", "LastActivityAtUtc", "LeaseExpiresAtUtc", "McpTransportBinding", "MeetingId", "ParticipantId", "RecoveryKeyHash", "ReliabilityMode", "State", "SupersededByConnectionId", "Transport")
SELECT "ID", "BindingVersion", "ConnectedAtUtc", "ConnectionGeneration", "CreatedAtUtc", "DeclaredContextCharacterLimit", "DisconnectReason", "DisconnectedAtUtc", "LastActivityAtUtc", "LeaseExpiresAtUtc", "McpTransportBinding", "MeetingId", "ParticipantId", "RecoveryKeyHash", "ReliabilityMode", "State", "SupersededByConnectionId", "Transport" FROM "AgentConnectionSessions";

CREATE TABLE "new_AgentContextCursors" (
    "ID" TEXT NOT NULL CONSTRAINT "PK_AgentContextCursors" PRIMARY KEY,
    "ActivityChangedAtUtc" TEXT NOT NULL,
    "ActivityRevision" INTEGER NOT NULL,
    "AllocatedThroughSequence" INTEGER NOT NULL,
    "ConnectionGeneration" INTEGER NOT NULL,
    "CurrentConnectionId" TEXT NULL,
    "DeliveredThroughSequence" INTEGER NOT NULL,
    "FirstJoinSnapshotSequence" INTEGER NOT NULL,
    "MeetingId" TEXT NOT NULL,
    "ParticipantId" TEXT NOT NULL,
    "RequiredReliabilityMode" TEXT NOT NULL DEFAULT '{mode}',
    "UpdatedAtUtc" TEXT NOT NULL,
    CONSTRAINT "AK_AgentContextCursors_ID_MeetingId" UNIQUE ("ID", "MeetingId"),
    CONSTRAINT "CK_AgentContextCursors_Sequences" CHECK (DeliveredThroughSequence BETWEEN 0 AND 9007199254740991 AND AllocatedThroughSequence BETWEEN 0 AND 9007199254740991 AND DeliveredThroughSequence <= AllocatedThroughSequence),
    CONSTRAINT "CK_AgentCursors_Recovery" CHECK (ConnectionGeneration BETWEEN 0 AND 9007199254740991 AND (CurrentConnectionId IS NULL OR ConnectionGeneration > 0) AND FirstJoinSnapshotSequence BETWEEN 0 AND AllocatedThroughSequence AND ActivityRevision BETWEEN 0 AND 9007199254740991 AND {cursorModeCheck}),
    CONSTRAINT "FK_AgentContextCursors_AgentConnectionSessions_CurrentConnectionId_MeetingId_ParticipantId_ConnectionGeneration" FOREIGN KEY ("CurrentConnectionId", "MeetingId", "ParticipantId", "ConnectionGeneration") REFERENCES "AgentConnectionSessions" ("ID", "MeetingId", "ParticipantId", "ConnectionGeneration") ON DELETE RESTRICT,
    CONSTRAINT "FK_AgentContextCursors_MeetingParticipants_ParticipantId_MeetingId" FOREIGN KEY ("ParticipantId", "MeetingId") REFERENCES "MeetingParticipants" ("ID", "MeetingId") ON DELETE RESTRICT,
    CONSTRAINT "FK_AgentContextCursors_Meetings_MeetingId" FOREIGN KEY ("MeetingId") REFERENCES "Meetings" ("ID") ON DELETE RESTRICT
);

INSERT INTO "new_AgentContextCursors" ("ID", "ActivityChangedAtUtc", "ActivityRevision", "AllocatedThroughSequence", "ConnectionGeneration", "CurrentConnectionId", "DeliveredThroughSequence", "FirstJoinSnapshotSequence", "MeetingId", "ParticipantId", "RequiredReliabilityMode", "UpdatedAtUtc")
SELECT "ID", "ActivityChangedAtUtc", "ActivityRevision", "AllocatedThroughSequence", "ConnectionGeneration", "CurrentConnectionId", "DeliveredThroughSequence", "FirstJoinSnapshotSequence", "MeetingId", "ParticipantId", "RequiredReliabilityMode", "UpdatedAtUtc" FROM "AgentContextCursors";

DROP TABLE "AgentConnectionSessions";

ALTER TABLE "new_AgentConnectionSessions" RENAME TO "AgentConnectionSessions";

CREATE UNIQUE INDEX "IX_AgentConnectionSessions_McpTransportBinding" ON "AgentConnectionSessions" ("McpTransportBinding");

CREATE UNIQUE INDEX "IX_AgentConnectionSessions_MeetingId_ParticipantId" ON "AgentConnectionSessions" ("MeetingId", "ParticipantId") WHERE State IN ('Connected', 'Activating');

CREATE INDEX "IX_AgentConnectionSessions_MeetingId_ParticipantId_State" ON "AgentConnectionSessions" ("MeetingId", "ParticipantId", "State");

CREATE INDEX "IX_AgentConnectionSessions_ParticipantId_MeetingId" ON "AgentConnectionSessions" ("ParticipantId", "MeetingId");

CREATE INDEX "IX_AgentConnectionSessions_State_LeaseExpiresAtUtc" ON "AgentConnectionSessions" ("State", "LeaseExpiresAtUtc");

CREATE INDEX "IX_AgentConnectionSessions_SupersededByConnectionId_MeetingId_ParticipantId" ON "AgentConnectionSessions" ("SupersededByConnectionId", "MeetingId", "ParticipantId");

DROP TABLE "AgentContextCursors";

ALTER TABLE "new_AgentContextCursors" RENAME TO "AgentContextCursors";

CREATE INDEX "IX_AgentContextCursors_CurrentConnectionId_MeetingId_ParticipantId_ConnectionGeneration" ON "AgentContextCursors" ("CurrentConnectionId", "MeetingId", "ParticipantId", "ConnectionGeneration");

CREATE UNIQUE INDEX "IX_AgentContextCursors_MeetingId_ParticipantId" ON "AgentContextCursors" ("MeetingId", "ParticipantId");

CREATE INDEX "IX_AgentContextCursors_ParticipantId_MeetingId" ON "AgentContextCursors" ("ParticipantId", "MeetingId");

CREATE TRIGGER agent_attempt_owner_insert BEFORE INSERT ON AgentTaskDeliveryAttempts
WHEN EXISTS (SELECT 1 FROM AgentReplyTasks t JOIN AgentConnectionSessions c ON c.ID = NEW.ConnectionSessionId
 WHERE t.ID = NEW.TaskId AND (t.AgentParticipantId != c.ParticipantId OR t.MeetingId != c.MeetingId))
BEGIN SELECT RAISE(ABORT, 'Agent attempt owner mismatch'); END;

CREATE TRIGGER agent_attempt_owner_update BEFORE UPDATE OF TaskId, ConnectionSessionId, MeetingId ON AgentTaskDeliveryAttempts
WHEN EXISTS (SELECT 1 FROM AgentReplyTasks t JOIN AgentConnectionSessions c ON c.ID = NEW.ConnectionSessionId
 WHERE t.ID = NEW.TaskId AND (t.AgentParticipantId != c.ParticipantId OR t.MeetingId != c.MeetingId))
BEGIN SELECT RAISE(ABORT, 'Agent attempt owner mismatch'); END;

CREATE TRIGGER agent_connection_owner_update BEFORE UPDATE OF ParticipantId, MeetingId ON AgentConnectionSessions
WHEN EXISTS (SELECT 1 FROM AgentTaskDeliveryAttempts a JOIN AgentReplyTasks t ON t.ID = a.TaskId
 WHERE a.ConnectionSessionId = NEW.ID AND (t.AgentParticipantId != NEW.ParticipantId OR t.MeetingId != NEW.MeetingId))
BEGIN SELECT RAISE(ABORT, 'Agent connection owner mismatch'); END;

CREATE TRIGGER agent_task_owner_update BEFORE UPDATE OF AgentParticipantId, MeetingId ON AgentReplyTasks
WHEN EXISTS (SELECT 1 FROM AgentTaskDeliveryAttempts a JOIN AgentConnectionSessions c ON c.ID = a.ConnectionSessionId
 WHERE a.TaskId = NEW.ID AND (c.ParticipantId != NEW.AgentParticipantId OR c.MeetingId != NEW.MeetingId))
 OR EXISTS (SELECT 1 FROM AgentRecoveryOperations r WHERE r.TaskId = NEW.ID AND r.ParticipantId != NEW.AgentParticipantId)
BEGIN SELECT RAISE(ABORT, 'Agent task owner mismatch'); END;
""");
        migrationBuilder.Sql("PRAGMA foreign_keys = ON;", suppressTransaction: true);
    }
}
