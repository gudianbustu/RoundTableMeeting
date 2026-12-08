using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoundTableMeeting.Repository.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class SeparateMeetingContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                PRAGMA defer_foreign_keys = ON;
                DROP TRIGGER agent_retry_owner_insert;
                DROP TRIGGER agent_retry_owner_update;
                DROP TRIGGER agent_collaboration_source_insert;
                DROP TRIGGER agent_collaboration_source_update;
                DROP TRIGGER agent_collaboration_reply_insert;
                DROP TRIGGER agent_collaboration_reply_update;
                DROP TRIGGER agent_collaboration_boundary_update;
                DROP TRIGGER message_scope_insert;
                DROP TRIGGER message_scope_immutable;
                DROP TRIGGER message_projection_insert;
                DROP TRIGGER participant_projection_insert;
                DROP TRIGGER agent_inbox_admission;
                DROP TRIGGER agent_inbox_reentry;
                DROP TRIGGER agent_attempt_owner_insert;
                DROP TRIGGER agent_attempt_owner_update;
                DROP TRIGGER agent_connection_owner_update;
                DROP TRIGGER agent_task_owner_update;

                -- Preserve the account stream position even when its last notification is discarded.
                CREATE TEMP TABLE account_position AS SELECT seq FROM sqlite_sequence WHERE name = 'AccountEventTargets';

                CREATE TABLE "new_AccountEventTargets" (
                    "Position" INTEGER NOT NULL CONSTRAINT "PK_AccountEventTargets" PRIMARY KEY AUTOINCREMENT,
                    "UserId" TEXT NOT NULL,
                    "MeetingId" TEXT NOT NULL,
                    "ParticipantId" TEXT NOT NULL,
                    "MembershipRevision" INTEGER NOT NULL,
                    "Availability" TEXT NULL,
                    "Type" TEXT NOT NULL,
                    "ID" TEXT NOT NULL
                );
                INSERT INTO "new_AccountEventTargets" (Position, UserId, MeetingId, ParticipantId, MembershipRevision, Availability, Type, ID)
                SELECT Position, UserId, MeetingId, ParticipantId, MembershipRevision, Availability, Type, ID FROM "AccountEventTargets" WHERE Type NOT IN ('RefreshAccountUnread', 'ShowHumanMention');

                CREATE TABLE "new_SessionInboxEntries" (
                    "ID" TEXT NOT NULL CONSTRAINT "PK_SessionInboxEntries" PRIMARY KEY,
                    "MeetingId" TEXT NOT NULL,
                    "ParticipantId" TEXT NOT NULL,
                    "RemovalEpoch" INTEGER NOT NULL,
                    "Purpose" TEXT NOT NULL,
                    "Guide" TEXT NOT NULL,
                    "Completed" INTEGER NOT NULL,
                    "Withdrawn" INTEGER NOT NULL,
                    CONSTRAINT "FK_SessionInboxEntries_MeetingParticipants_ParticipantId_MeetingId" FOREIGN KEY ("ParticipantId", "MeetingId") REFERENCES "MeetingParticipants" ("ID", "MeetingId") ON DELETE CASCADE
                );
                INSERT INTO "new_SessionInboxEntries" (ID, MeetingId, ParticipantId, RemovalEpoch, Purpose, Guide, Completed, Withdrawn)
                SELECT ID, MeetingId, ParticipantId, RemovalEpoch, Purpose, Guide, Completed, Withdrawn FROM "SessionInboxEntries";

                CREATE TABLE "new_AgentConnectionSessions" (
                    "ID" TEXT NOT NULL CONSTRAINT "PK_AgentConnectionSessions" PRIMARY KEY,
                    "ReliabilityMode" TEXT NOT NULL DEFAULT 'explicit_ack_v1',
                    "ConnectionGeneration" INTEGER NOT NULL DEFAULT 1,
                    "BindingVersion" INTEGER NOT NULL DEFAULT 1,
                    "RecoveryKeyHash" TEXT NULL,
                    "LeaseExpiresAtUtc" TEXT NULL,
                    "DisconnectReason" TEXT NULL,
                    "SupersededByConnectionId" TEXT NULL,
                    "MeetingId" TEXT NOT NULL,
                    "ParticipantId" TEXT NOT NULL,
                    "Transport" TEXT NOT NULL,
                    "State" TEXT NOT NULL,
                    "McpTransportBinding" TEXT NOT NULL,
                    "ConnectedAtUtc" TEXT NOT NULL,
                    "LastActivityAtUtc" TEXT NOT NULL,
                    "DisconnectedAtUtc" TEXT NULL,
                    "CreatedAtUtc" TEXT NOT NULL,
                    CONSTRAINT "AK_AgentConnectionSessions_ID_MeetingId" UNIQUE ("ID", "MeetingId"),
                    CONSTRAINT "AK_AgentConnectionSessions_ID_MeetingId_ParticipantId" UNIQUE ("ID", "MeetingId", "ParticipantId"),
                    CONSTRAINT "AK_AgentConnectionSessions_ID_MeetingId_ParticipantId_ConnectionGeneration" UNIQUE ("ID", "MeetingId", "ParticipantId", "ConnectionGeneration"),
                    CONSTRAINT "CK_AgentConnections_Mode" CHECK ((ReliabilityMode = 'explicit_ack_v1' AND RecoveryKeyHash IS NOT NULL AND length(RecoveryKeyHash) = 64 AND RecoveryKeyHash NOT GLOB '*[^0-9A-Fa-f]*' AND (State != 'Connected' OR LeaseExpiresAtUtc IS NOT NULL))),
                    CONSTRAINT "CK_AgentConnections_Replacement" CHECK (SupersededByConnectionId IS NULL OR (State = 'Superseded' AND SupersededByConnectionId != ID)),
                    CONSTRAINT "CK_AgentConnections_Versions" CHECK (ConnectionGeneration BETWEEN 1 AND 9007199254740991 AND BindingVersion BETWEEN 1 AND 9007199254740991),
                    CONSTRAINT "CK_AgentConnectionSessions_State" CHECK (State IN ('Connected', 'Disconnected', 'Activating', 'Superseded')),
                    CONSTRAINT "CK_AgentConnectionSessions_StateTimes" CHECK ((State IN ('Connected', 'Activating') AND DisconnectedAtUtc IS NULL) OR (State IN ('Disconnected', 'Superseded') AND DisconnectedAtUtc IS NOT NULL)),
                    CONSTRAINT "FK_AgentConnectionSessions_AgentConnectionSessions_SupersededByConnectionId_MeetingId_ParticipantId" FOREIGN KEY ("SupersededByConnectionId", "MeetingId", "ParticipantId") REFERENCES "new_AgentConnectionSessions" ("ID", "MeetingId", "ParticipantId") ON DELETE RESTRICT,
                    CONSTRAINT "FK_AgentConnectionSessions_MeetingParticipants_ParticipantId_MeetingId" FOREIGN KEY ("ParticipantId", "MeetingId") REFERENCES "MeetingParticipants" ("ID", "MeetingId") ON DELETE RESTRICT,
                    CONSTRAINT "FK_AgentConnectionSessions_Meetings_MeetingId" FOREIGN KEY ("MeetingId") REFERENCES "Meetings" ("ID") ON DELETE RESTRICT
                );
                INSERT INTO "new_AgentConnectionSessions" (ID, ReliabilityMode, ConnectionGeneration, BindingVersion, RecoveryKeyHash, LeaseExpiresAtUtc, DisconnectReason, SupersededByConnectionId, MeetingId, ParticipantId, Transport, State, McpTransportBinding, ConnectedAtUtc, LastActivityAtUtc, DisconnectedAtUtc, CreatedAtUtc)
                SELECT ID, ReliabilityMode, ConnectionGeneration, BindingVersion, RecoveryKeyHash, LeaseExpiresAtUtc, DisconnectReason, SupersededByConnectionId, MeetingId, ParticipantId, Transport, State, McpTransportBinding, ConnectedAtUtc, LastActivityAtUtc, DisconnectedAtUtc, CreatedAtUtc FROM "AgentConnectionSessions";

                CREATE TABLE "new_AgentRecoveryOperations" (
                    "ID" TEXT NOT NULL CONSTRAINT "PK_AgentRecoveryOperations" PRIMARY KEY,
                    "MeetingId" TEXT NOT NULL,
                    "ParticipantId" TEXT NOT NULL,
                    "OperationKind" TEXT NOT NULL,
                    "OperationId" TEXT NOT NULL,
                    "RequestFingerprint" TEXT NOT NULL,
                    "NormalizedDisplayName" TEXT NULL,
                    "ConnectionSessionId" TEXT NULL,
                    "ResultConnectionId" TEXT NULL,
                    "ResultConnectionGeneration" INTEGER NULL,
                    "ResultBindingVersion" INTEGER NULL,
                    "TargetTransportBinding" TEXT NULL,
                    "CreatedAtUtc" TEXT NOT NULL,
                    CONSTRAINT "CK_AgentOperations_Fingerprint" CHECK (length(RequestFingerprint) = 64 AND RequestFingerprint NOT GLOB '*[^0-9A-Fa-f]*'),
                    CONSTRAINT "CK_AgentOperations_Result" CHECK ((OperationKind IN ('Join', 'Resume') AND ResultConnectionGeneration IS NOT NULL AND ResultBindingVersion IS NOT NULL AND ResultConnectionGeneration BETWEEN 1 AND 9007199254740991 AND ResultBindingVersion BETWEEN 1 AND 9007199254740991 AND TargetTransportBinding IS NOT NULL)),
                    CONSTRAINT "CK_AgentOperations_Scope" CHECK ((OperationKind = 'Join' AND NormalizedDisplayName IS NOT NULL AND ConnectionSessionId IS NULL AND ResultConnectionId IS NOT NULL) OR (OperationKind = 'Resume' AND NormalizedDisplayName IS NULL AND ConnectionSessionId IS NOT NULL AND ResultConnectionId IS NOT NULL AND ConnectionSessionId = ResultConnectionId)),
                    CONSTRAINT "FK_AgentRecoveryOperations_AgentConnectionSessions_ResultConnectionId_MeetingId_ParticipantId_ResultConnectionGeneration" FOREIGN KEY ("ResultConnectionId", "MeetingId", "ParticipantId", "ResultConnectionGeneration") REFERENCES "new_AgentConnectionSessions" ("ID", "MeetingId", "ParticipantId", "ConnectionGeneration") ON DELETE RESTRICT,
                    CONSTRAINT "FK_AgentRecoveryOperations_MeetingParticipants_ParticipantId_MeetingId" FOREIGN KEY ("ParticipantId", "MeetingId") REFERENCES "MeetingParticipants" ("ID", "MeetingId") ON DELETE RESTRICT
                );
                INSERT INTO "new_AgentRecoveryOperations" (ID, MeetingId, ParticipantId, OperationKind, OperationId, RequestFingerprint, NormalizedDisplayName, ConnectionSessionId, ResultConnectionId, ResultConnectionGeneration, ResultBindingVersion, TargetTransportBinding, CreatedAtUtc)
                SELECT ID, MeetingId, ParticipantId, OperationKind, OperationId, RequestFingerprint, NormalizedDisplayName, ConnectionSessionId, ResultConnectionId, ResultConnectionGeneration, ResultBindingVersion, TargetTransportBinding, CreatedAtUtc FROM "AgentRecoveryOperations" WHERE OperationKind IN ('Join', 'Resume');

                CREATE TABLE "new_AgentContextCursors" (
                    "ID" TEXT NOT NULL CONSTRAINT "PK_AgentContextCursors" PRIMARY KEY,
                    "MeetingId" TEXT NOT NULL,
                    "ParticipantId" TEXT NOT NULL,
                    "UpdatedAtUtc" TEXT NOT NULL,
                    "CurrentConnectionId" TEXT NULL,
                    "ConnectionGeneration" INTEGER NOT NULL,
                    "RequiredReliabilityMode" TEXT NOT NULL DEFAULT 'explicit_ack_v1',
                    "ActivityRevision" INTEGER NOT NULL,
                    "ActivityChangedAtUtc" TEXT NOT NULL,
                    CONSTRAINT "AK_AgentContextCursors_ID_MeetingId" UNIQUE ("ID", "MeetingId"),
                    CONSTRAINT "CK_AgentCursors_Recovery" CHECK (ConnectionGeneration BETWEEN 0 AND 9007199254740991 AND (CurrentConnectionId IS NULL OR ConnectionGeneration > 0) AND ActivityRevision BETWEEN 0 AND 9007199254740991 AND RequiredReliabilityMode = 'explicit_ack_v1'),
                    CONSTRAINT "FK_AgentContextCursors_AgentConnectionSessions_CurrentConnectionId_MeetingId_ParticipantId_ConnectionGeneration" FOREIGN KEY ("CurrentConnectionId", "MeetingId", "ParticipantId", "ConnectionGeneration") REFERENCES "new_AgentConnectionSessions" ("ID", "MeetingId", "ParticipantId", "ConnectionGeneration") ON DELETE RESTRICT,
                    CONSTRAINT "FK_AgentContextCursors_MeetingParticipants_ParticipantId_MeetingId" FOREIGN KEY ("ParticipantId", "MeetingId") REFERENCES "MeetingParticipants" ("ID", "MeetingId") ON DELETE RESTRICT,
                    CONSTRAINT "FK_AgentContextCursors_Meetings_MeetingId" FOREIGN KEY ("MeetingId") REFERENCES "Meetings" ("ID") ON DELETE RESTRICT
                );
                INSERT INTO "new_AgentContextCursors" (ID, MeetingId, ParticipantId, UpdatedAtUtc, CurrentConnectionId, ConnectionGeneration, RequiredReliabilityMode, ActivityRevision, ActivityChangedAtUtc)
                SELECT ID, MeetingId, ParticipantId, UpdatedAtUtc, CurrentConnectionId, ConnectionGeneration, RequiredReliabilityMode, ActivityRevision, ActivityChangedAtUtc FROM "AgentContextCursors";

                DROP TABLE "AccountEventTargets";
                DROP TABLE "SessionInboxEntries";
                DROP TABLE "AgentRecoveryOperations";
                DROP TABLE "AgentContextCursors";
                DROP TABLE "AgentInitialContextDeliveries";
                DROP TABLE "AgentInboxStarts";
                DROP TABLE "AgentTaskDeliveryAttempts";
                DROP TABLE "AgentReplyTasks";
                DROP TABLE "AgentCollaborationBoundaries";
                DROP TABLE "MeetingDiscussionTurns";
                DROP TABLE "MeetingDiscussionChanges";
                DROP TABLE "MeetingAttachments";
                DROP TABLE "ParticipantMessageViews";
                DROP TABLE "ParticipantMessageCounters";
                DROP TABLE "MessageEventDeliveries";
                DROP TABLE "MessageAppendedEvents";
                DROP TABLE "MessageMentions";
                DROP TABLE "MeetingMessages";
                DROP TABLE "AgentConnectionSessions";
                ALTER TABLE "new_AgentConnectionSessions" RENAME TO "AgentConnectionSessions";
                CREATE UNIQUE INDEX "IX_AgentConnectionSessions_McpTransportBinding" ON "AgentConnectionSessions" ("McpTransportBinding");
                CREATE UNIQUE INDEX "IX_AgentConnectionSessions_MeetingId_ParticipantId" ON "AgentConnectionSessions" ("MeetingId", "ParticipantId") WHERE State IN ('Connected', 'Activating');
                CREATE INDEX "IX_AgentConnectionSessions_MeetingId_ParticipantId_State" ON "AgentConnectionSessions" ("MeetingId", "ParticipantId", "State");
                CREATE INDEX "IX_AgentConnectionSessions_ParticipantId_MeetingId" ON "AgentConnectionSessions" ("ParticipantId", "MeetingId");
                CREATE INDEX "IX_AgentConnectionSessions_State_LeaseExpiresAtUtc" ON "AgentConnectionSessions" ("State", "LeaseExpiresAtUtc");
                CREATE INDEX "IX_AgentConnectionSessions_SupersededByConnectionId_MeetingId_ParticipantId" ON "AgentConnectionSessions" ("SupersededByConnectionId", "MeetingId", "ParticipantId");
                ALTER TABLE "new_AgentContextCursors" RENAME TO "AgentContextCursors";
                CREATE INDEX "IX_AgentContextCursors_CurrentConnectionId_MeetingId_ParticipantId_ConnectionGeneration" ON "AgentContextCursors" ("CurrentConnectionId", "MeetingId", "ParticipantId", "ConnectionGeneration");
                CREATE UNIQUE INDEX "IX_AgentContextCursors_MeetingId_ParticipantId" ON "AgentContextCursors" ("MeetingId", "ParticipantId");
                CREATE INDEX "IX_AgentContextCursors_ParticipantId_MeetingId" ON "AgentContextCursors" ("ParticipantId", "MeetingId");
                ALTER TABLE "new_AgentRecoveryOperations" RENAME TO "AgentRecoveryOperations";
                CREATE UNIQUE INDEX "IX_AgentRecoveryOperations_MeetingId_ConnectionSessionId_OperationId" ON "AgentRecoveryOperations" ("MeetingId", "ConnectionSessionId", "OperationId") WHERE OperationKind = 'Resume';
                CREATE UNIQUE INDEX "IX_AgentRecoveryOperations_MeetingId_NormalizedDisplayName_OperationId" ON "AgentRecoveryOperations" ("MeetingId", "NormalizedDisplayName", "OperationId") WHERE OperationKind = 'Join';
                CREATE INDEX "IX_AgentRecoveryOperations_ParticipantId_MeetingId" ON "AgentRecoveryOperations" ("ParticipantId", "MeetingId");
                CREATE INDEX "IX_AgentRecoveryOperations_ResultConnectionId_MeetingId_ParticipantId_ResultConnectionGeneration" ON "AgentRecoveryOperations" ("ResultConnectionId", "MeetingId", "ParticipantId", "ResultConnectionGeneration");
                ALTER TABLE "new_SessionInboxEntries" RENAME TO "SessionInboxEntries";
                CREATE INDEX "IX_SessionInboxEntries_MeetingId_ParticipantId_RemovalEpoch_Completed" ON "SessionInboxEntries" ("MeetingId", "ParticipantId", "RemovalEpoch", "Completed");
                CREATE INDEX "IX_SessionInboxEntries_ParticipantId_MeetingId" ON "SessionInboxEntries" ("ParticipantId", "MeetingId");
                ALTER TABLE "new_AccountEventTargets" RENAME TO "AccountEventTargets";
                CREATE UNIQUE INDEX "IX_AccountEventTargets_ID" ON "AccountEventTargets" ("ID");
                CREATE INDEX "IX_AccountEventTargets_UserId_Position" ON "AccountEventTargets" ("UserId", "Position");

                UPDATE sqlite_sequence SET seq = MAX(seq, COALESCE((SELECT seq FROM account_position), 0)) WHERE name = 'AccountEventTargets';
                DROP TABLE account_position;
                DELETE FROM WebEventTargets WHERE Type IN ('AppendPublicMessage', 'AppendPrivateMessage', 'UpdateDiscussionMode');
                ALTER TABLE MeetingParticipants DROP COLUMN LeftThroughSequence;
                ALTER TABLE MeetingLeaveOperations DROP COLUMN VisibleThroughSequence;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Removed meeting content cannot be restored.");
    }
}
