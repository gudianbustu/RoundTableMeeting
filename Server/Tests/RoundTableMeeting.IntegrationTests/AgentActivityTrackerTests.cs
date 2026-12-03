using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.AgentCollaboration;
using ContractAuthorKind = RoundTableMeeting.Abstraction.Contracts.RealtimeChat.MessageAuthorKind;

namespace RoundTableMeeting.IntegrationTests;

public sealed class AgentActivityTrackerTests
{
    [Fact]
    public void NormalizeActivityNoteIsSoftFailCollapsesWhitespaceStripsControlCharsAndTruncatesByRune()
    {
        Assert.Equal(AgentActivityTracker.DefaultLongTaskText, AgentActivityTracker.NormalizeActivityNote(null));
        Assert.Equal(AgentActivityTracker.DefaultLongTaskText, AgentActivityTracker.NormalizeActivityNote("   \r\n\t\u0000\u0007  "));
        Assert.Equal("正在 对比 结果", AgentActivityTracker.NormalizeActivityNote("  \t正在\r\n\n  对比\u0007  结果  "));
        Assert.Equal("a b", AgentActivityTracker.NormalizeActivityNote("a \u0001 b"));

        // 31 ASCII + 1 surrogate pair emoji = 32 runes; trailing extra text must not leave dangling space or split surrogate pair.
        var thirtyOne = new string('a', 31);
        var withEmoji = thirtyOne + "😀extra";
        var normalizedEmoji = AgentActivityTracker.NormalizeActivityNote(withEmoji);
        Assert.Equal(32, normalizedEmoji.EnumerateRunes().Count());
        Assert.EndsWith("😀", normalizedEmoji, StringComparison.Ordinal);

        // 31 ASCII + space + "b" -> truncating at 32 runes must not leave trailing space.
        var spaceAtBoundary = thirtyOne + " b";
        var normalizedSpaceBoundary = AgentActivityTracker.NormalizeActivityNote(spaceAtBoundary);
        Assert.Equal(thirtyOne, normalizedSpaceBoundary);

        // Unpaired surrogate must never throw.
        var unpaired = AgentActivityTracker.NormalizeActivityNote("test\uD800end");
        Assert.False(string.IsNullOrWhiteSpace(unpaired));
    }

    [Fact]
    public async Task FiveStateTransitionsAndOptionalMessageDebounceWorkAsDesigned()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        var recorder = new RecordingNotifier();
        var tracker = new AgentActivityTracker(recorder, clock);

        var meetingId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        var humanId = Guid.NewGuid();

        await tracker.EnterBaselineAsync(meetingId, agentId, cancellationToken: ct);
        Assert.Equal("standby", Assert.Single(tracker.GetSnapshot(meetingId, humanId)).State);

        // Idle renew_agent_lease without activityNote must keep standby/awaiting_wakeup and NOT enter working.
        var idleCount = recorder.Events.Count;
        await tracker.EnterWorkingAsync(meetingId, agentId, null, AgentActivityTracker.DefaultLongTaskText, isLeaseRenew: true, cancellationToken: ct);
        Assert.Equal("standby", Assert.Single(tracker.GetSnapshot(meetingId, humanId)).State);
        Assert.Null(Assert.Single(tracker.GetSnapshot(meetingId, humanId)).ActivityText);
        Assert.Equal(idleCount, recorder.Events.Count);

        // Idle renew_agent_lease with explicit activityNote enters working.
        await tracker.EnterWorkingAsync(meetingId, agentId, "主动整理资料", AgentActivityTracker.DefaultLongTaskText, isLeaseRenew: true, cancellationToken: ct);
        var explicitWorking = Assert.Single(tracker.GetSnapshot(meetingId, humanId));
        Assert.Equal("working", explicitWorking.State);
        Assert.Equal("主动整理资料", explicitWorking.ActivityText);
        await tracker.ReturnToBaselineAsync(meetingId, agentId, ct);

        // Switch baseline to awaiting_wakeup via wakeup listenMode; idle renew_agent_lease keeps awaiting_wakeup.
        await tracker.EnterWaitAsync(meetingId, agentId, AgentActivityTracker.WakeupListenMode, ct);
        var wakeupCount = recorder.Events.Count;
        await tracker.EnterWorkingAsync(meetingId, agentId, "   \r\n\t ", AgentActivityTracker.DefaultLongTaskText, AgentActivityTracker.WakeupListenMode, isLeaseRenew: true, cancellationToken: ct);
        Assert.Equal("awaiting_wakeup", Assert.Single(tracker.GetSnapshot(meetingId, humanId)).State);
        Assert.Equal(wakeupCount, recorder.Events.Count);

        // Optional message delivered -> debounced. Skip/Wait within debounce window cancels broadcast!
        var optionalMsg1 = new MessageDto(Guid.NewGuid(), meetingId, 1, new(humanId, ContractAuthorKind.Human, "Alice"), "hello", [], clock.GetUtcNow())
        {
            Visibility = "public",
            OptionalAgentResponse = true
        };
        var countBeforeDebounce = recorder.Events.Count;
        await tracker.OnMessagesDeliveredAsync(meetingId, agentId, [optionalMsg1], cancellationToken: ct);
        await Task.Delay(100, ct);
        await tracker.ReturnToBaselineAsync(meetingId, agentId, ct);
        await Task.Delay(1700, ct);
        Assert.Equal(countBeforeDebounce, recorder.Events.Count);
        Assert.Equal("awaiting_wakeup", Assert.Single(tracker.GetSnapshot(meetingId, humanId)).State);

        // Switch back to active standby and deliver optional message without skip -> 1.5s debounce fires!
        await tracker.EnterWaitAsync(meetingId, agentId, null, ct);
        var optionalMsg2 = new MessageDto(Guid.NewGuid(), meetingId, 2, new(humanId, ContractAuthorKind.Human, "Alice"), "hello2", [], clock.GetUtcNow())
        {
            Visibility = "public",
            OptionalAgentResponse = true
        };
        await tracker.OnMessagesDeliveredAsync(meetingId, agentId, [optionalMsg2], cancellationToken: ct);
        await Task.Delay(1800, ct);
        var afterDebounce = Assert.Single(tracker.GetSnapshot(meetingId, humanId));
        Assert.Equal("processing", afterDebounce.State);
        Assert.Equal("public", afterDebounce.Scope);
        Assert.Equal(AgentActivityTracker.DefaultProcessingText, afterDebounce.ActivityText);

        // Working transition updates text & TTL.
        await tracker.EnterWorkingAsync(meetingId, agentId, "正在对比方案", AgentActivityTracker.DefaultLongTaskText, isLeaseRenew: true, cancellationToken: ct);
        var working = Assert.Single(tracker.GetSnapshot(meetingId, humanId));
        Assert.Equal("working", working.State);
        Assert.Equal("正在对比方案", working.ActivityText);
        Assert.Equal(clock.GetUtcNow().AddSeconds(180), working.ExpiresAt);

        // TTL expiry decays back to standby.
        clock.Advance(TimeSpan.FromSeconds(181));
        await tracker.ExpireAsync(ct);
        var decayed = Assert.Single(tracker.GetSnapshot(meetingId, humanId));
        Assert.Equal("standby", decayed.State);
        Assert.Null(decayed.ActivityText);

        // Wakeup channel survives lease-expiry-only offline check, explicit offline removes entry.
        await tracker.EnterWaitAsync(meetingId, agentId, AgentActivityTracker.WakeupListenMode, ct);
        await tracker.MarkOfflineAsync(meetingId, agentId, onlyIfNoWakeupChannel: true, cancellationToken: ct);
        Assert.Equal("awaiting_wakeup", Assert.Single(tracker.GetSnapshot(meetingId, humanId)).State);

        await tracker.MarkOfflineAsync(meetingId, agentId, onlyIfNoWakeupChannel: false, cancellationToken: ct);
        Assert.Empty(tracker.GetSnapshot(meetingId, humanId));
        Assert.Equal("offline", recorder.Events[^1].State);
    }

    [Fact]
    public async Task PrivateActivityIsProjectedToBaselineForThirdPartiesAndCreator()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        var recorder = new RecordingNotifier();
        var tracker = new AgentActivityTracker(recorder, clock);

        var meetingId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        var peerId = Guid.NewGuid();
        var creatorId = Guid.NewGuid();
        var thirdPartyId = Guid.NewGuid();

        await tracker.EnterBaselineAsync(meetingId, agentId, cancellationToken: ct);
        var baselineCreator = Assert.Single(tracker.GetSnapshot(meetingId, creatorId));
        var baselineThird = Assert.Single(tracker.GetSnapshot(meetingId, thirdPartyId));
        recorder.Clear();

        clock.Advance(TimeSpan.FromSeconds(5));
        var privateMsg = new MessageDto(Guid.NewGuid(), meetingId, 1, new(peerId, ContractAuthorKind.Human, "Bob"), "secret", [], clock.GetUtcNow())
        {
            Visibility = "private",
            Recipient = new(agentId, "Agent")
        };
        await tracker.OnMessagesDeliveredAsync(meetingId, agentId, [privateMsg], cancellationToken: ct);

        // During private processing, working must preserve private scope.
        clock.Advance(TimeSpan.FromSeconds(5));
        await tracker.EnterWorkingAsync(meetingId, agentId, "私密计算中", AgentActivityTracker.DefaultLongTaskText, isLeaseRenew: true, cancellationToken: ct);

        var peerView = Assert.Single(tracker.GetSnapshot(meetingId, peerId));
        Assert.Equal("working", peerView.State);
        Assert.Equal("private", peerView.Scope);
        Assert.Equal(peerId, peerView.PeerParticipantId);
        Assert.Equal("私密计算中", peerView.ActivityText);

        var agentSelfView = Assert.Single(tracker.GetSnapshot(meetingId, agentId));
        Assert.Equal("working", agentSelfView.State);
        Assert.Equal("private", agentSelfView.Scope);

        foreach (var (outsider, initial) in new[] { (creatorId, baselineCreator), (thirdPartyId, baselineThird) })
        {
            var view = Assert.Single(tracker.GetSnapshot(meetingId, outsider));
            Assert.Equal("standby", view.State);
            Assert.Equal(initial.Revision, view.Revision);
            Assert.Equal(initial.ChangedAt, view.ChangedAt);
            Assert.Null(view.Scope);
            Assert.Null(view.PeerParticipantId);
            Assert.Null(view.ActivityText);
            Assert.Null(view.ExpiresAt);
        }

        // Sending/replying clears private scope back to standby via targeted push ONLY (0 group broadcasts).
        clock.Advance(TimeSpan.FromSeconds(5));
        await tracker.ReturnToBaselineAsync(meetingId, agentId, ct);
        var cleared = Assert.Single(tracker.GetSnapshot(meetingId, peerId));
        Assert.Equal("standby", cleared.State);
        Assert.Null(cleared.Scope);
        Assert.Null(cleared.PeerParticipantId);
        Assert.Null(cleared.ActivityText);
        Assert.Empty(recorder.PublicBroadcasts);
        Assert.Equal(3, recorder.TargetedCalls.Count);
        Assert.All(recorder.TargetedCalls, call => Assert.True(call.Participants.SetEquals([agentId, peerId])));

        foreach (var (outsider, initial) in new[] { (creatorId, baselineCreator), (thirdPartyId, baselineThird) })
        {
            var view = Assert.Single(tracker.GetSnapshot(meetingId, outsider));
            Assert.Equal("standby", view.State);
            Assert.Equal(initial.Revision, view.Revision);
            Assert.Equal(initial.ChangedAt, view.ChangedAt);
        }

        // Private TTL expiry must also be targeted ONLY to [agentId, peerId] with 0 group broadcasts and unchanged outsider Revision/ChangedAt.
        recorder.Clear();
        clock.Advance(TimeSpan.FromSeconds(5));
        var privateMsg2 = new MessageDto(Guid.NewGuid(), meetingId, 2, new(peerId, ContractAuthorKind.Human, "Bob"), "secret2", [], clock.GetUtcNow())
        {
            Visibility = "private",
            Recipient = new(agentId, "Agent")
        };
        await tracker.OnMessagesDeliveredAsync(meetingId, agentId, [privateMsg2], cancellationToken: ct);
        clock.Advance(TimeSpan.FromSeconds(91));
        await tracker.ExpireAsync(ct);
        Assert.Empty(recorder.PublicBroadcasts);
        Assert.Equal(2, recorder.TargetedCalls.Count);
        foreach (var (outsider, initial) in new[] { (creatorId, baselineCreator), (thirdPartyId, baselineThird) })
        {
            var view = Assert.Single(tracker.GetSnapshot(meetingId, outsider));
            Assert.Equal(initial.Revision, view.Revision);
            Assert.Equal(initial.ChangedAt, view.ChangedAt);
        }

        // If public baseline changes while returning from private processing (e.g. awaiting_wakeup -> standby via EnterWaitAsync(null)),
        // public group receives strictly +1 PublicRevision while private peers receive the higher internal Revision.
        await tracker.EnterWaitAsync(meetingId, agentId, AgentActivityTracker.WakeupListenMode, ct);
        var prevPublicRev = Assert.Single(tracker.GetSnapshot(meetingId, thirdPartyId)).Revision;
        recorder.Clear();
        await tracker.OnMessagesDeliveredAsync(meetingId, agentId, [privateMsg2], cancellationToken: ct);
        var privateProcessingRev = recorder.TargetedCalls[^1].Activity.Revision;
        await tracker.EnterWaitAsync(meetingId, agentId, listenMode: null, ct);

        var publicUpdate = Assert.Single(recorder.PublicBroadcasts);
        Assert.Equal("standby", publicUpdate.State);
        Assert.Null(publicUpdate.Scope);
        Assert.Equal(prevPublicRev + 1, publicUpdate.Revision);

        var targetedFallback = recorder.TargetedCalls[^1];
        Assert.Equal("standby", targetedFallback.Activity.State);
        Assert.True(targetedFallback.Participants.SetEquals([agentId, peerId]));
        Assert.True(targetedFallback.Activity.Revision > privateProcessingRev);
        Assert.Equal(prevPublicRev + 1, Assert.Single(tracker.GetSnapshot(meetingId, thirdPartyId)).Revision);
        Assert.Equal(targetedFallback.Activity.Revision, Assert.Single(tracker.GetSnapshot(meetingId, peerId)).Revision);

        // Same dual-path check when falling back from private working after baseline changed (awaiting_wakeup -> standby -> ReturnToBaselineAsync).
        await tracker.EnterWaitAsync(meetingId, agentId, AgentActivityTracker.WakeupListenMode, ct);
        prevPublicRev = Assert.Single(tracker.GetSnapshot(meetingId, thirdPartyId)).Revision;
        recorder.Clear();
        await tracker.OnMessagesDeliveredAsync(meetingId, agentId, [privateMsg2], cancellationToken: ct);
        await tracker.EnterWorkingAsync(meetingId, agentId, "私密长任务", AgentActivityTracker.DefaultLongTaskText, isLeaseRenew: true, cancellationToken: ct);
        var privateWorkingRev = recorder.TargetedCalls[^1].Activity.Revision;
        await tracker.EnterWaitAsync(meetingId, agentId, listenMode: null, ct); // keeps working, updates BaselineState to standby
        Assert.Empty(recorder.PublicBroadcasts);
        await tracker.ReturnToBaselineAsync(meetingId, agentId, ct);

        var workingPublicUpdate = Assert.Single(recorder.PublicBroadcasts);
        Assert.Equal("standby", workingPublicUpdate.State);
        Assert.Equal(prevPublicRev + 1, workingPublicUpdate.Revision);
        var workingTargetedFallback = recorder.TargetedCalls[^1];
        Assert.Equal("standby", workingTargetedFallback.Activity.State);
        Assert.True(workingTargetedFallback.Activity.Revision > privateWorkingRev);

        // Subsequent public processing after private history also increments PublicRevision strictly by +1.
        recorder.Clear();
        var publicMsg = new MessageDto(Guid.NewGuid(), meetingId, 3, new(thirdPartyId, ContractAuthorKind.Human, "Charlie"), "@Agent hi", [new(agentId, "Agent", 0, 6)], clock.GetUtcNow())
        {
            Visibility = "public"
        };
        await tracker.OnMessagesDeliveredAsync(meetingId, agentId, [publicMsg], cancellationToken: ct);
        var publicProcessing = Assert.Single(recorder.PublicBroadcasts);
        Assert.Equal("processing", publicProcessing.State);
        Assert.Equal(prevPublicRev + 2, publicProcessing.Revision);
        Assert.True(recorder.TargetedCalls[^1].Activity.Revision > workingTargetedFallback.Activity.Revision);
    }

    [Fact]
    public async Task OfflineAndReconnectPreservesMonotonicRevisionForPrivatePeerWithoutPublicJump()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        var recorder = new RecordingNotifier();
        var tracker = new AgentActivityTracker(recorder, clock);

        var meetingId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        var peerId = Guid.NewGuid();
        var thirdPartyId = Guid.NewGuid();

        // 1. Initial join -> standby
        await tracker.EnterBaselineAsync(meetingId, agentId, cancellationToken: ct);
        var initialPublicRev = Assert.Single(recorder.PublicBroadcasts).Revision;

        // 2. Private chat pushes peer's revision much higher than PublicRevision
        recorder.Clear();
        var priv1 = new MessageDto(Guid.NewGuid(), meetingId, 1, new(peerId, ContractAuthorKind.Human, "Bob"), "p1", [], clock.GetUtcNow())
        {
            Visibility = "private",
            Recipient = new(agentId, "Agent")
        };
        await tracker.OnMessagesDeliveredAsync(meetingId, agentId, [priv1], cancellationToken: ct);
        await tracker.EnterWorkingAsync(meetingId, agentId, "私聊任务1", AgentActivityTracker.DefaultLongTaskText, isLeaseRenew: true, cancellationToken: ct);
        await tracker.EnterWorkingAsync(meetingId, agentId, "私聊任务2", AgentActivityTracker.DefaultLongTaskText, isLeaseRenew: true, cancellationToken: ct);
        await tracker.ReturnToBaselineAsync(meetingId, agentId, ct);
        var peerPreOfflineRev = Assert.Single(tracker.GetSnapshot(meetingId, peerId)).Revision;
        Assert.True(peerPreOfflineRev > initialPublicRev);
        Assert.Empty(recorder.PublicBroadcasts);

        // 3. Agent goes offline (removes entry from entries dictionary)
        recorder.Clear();
        await tracker.MarkOfflineAsync(meetingId, agentId, cancellationToken: ct);
        var offlinePublic = Assert.Single(recorder.PublicBroadcasts);
        Assert.Equal("offline", offlinePublic.State);
        Assert.Equal(initialPublicRev + 1, offlinePublic.Revision);
        var offlineTargeted = Assert.Single(recorder.TargetedCalls);
        Assert.Equal("offline", offlineTargeted.Activity.State);
        Assert.True(offlineTargeted.Participants.SetEquals([agentId, peerId]));
        Assert.True(offlineTargeted.Activity.Revision > peerPreOfflineRev);

        // 4. Agent reconnects -> standby (entry rebuilt from lastPublicRevisions & lastPrivatePeerRevisions)
        recorder.Clear();
        await tracker.EnterBaselineAsync(meetingId, agentId, cancellationToken: ct);
        var reconnectPublic = Assert.Single(recorder.PublicBroadcasts);
        Assert.Equal("standby", reconnectPublic.State);
        Assert.Equal(initialPublicRev + 2, reconnectPublic.Revision);

        var reconnectPeer = Assert.Single(recorder.TargetedCalls);
        Assert.Equal("standby", reconnectPeer.Activity.State);
        Assert.True(reconnectPeer.Participants.SetEquals([agentId, peerId]));
        Assert.True(reconnectPeer.Activity.Revision > offlineTargeted.Activity.Revision);
        Assert.Equal(initialPublicRev + 2, Assert.Single(tracker.GetSnapshot(meetingId, thirdPartyId)).Revision);
        Assert.Equal(reconnectPeer.Activity.Revision, Assert.Single(tracker.GetSnapshot(meetingId, peerId)).Revision);

        // 5. Subsequent public processing -> public sees strictly +1, peer sees > reconnect standby revision
        recorder.Clear();
        var publicMsg = new MessageDto(Guid.NewGuid(), meetingId, 2, new(thirdPartyId, ContractAuthorKind.Human, "Charlie"), "@Agent check", [new(agentId, "Agent", 0, 6)], clock.GetUtcNow())
        {
            Visibility = "public"
        };
        await tracker.OnMessagesDeliveredAsync(meetingId, agentId, [publicMsg], cancellationToken: ct);
        var processingPublic = Assert.Single(recorder.PublicBroadcasts);
        Assert.Equal("processing", processingPublic.State);
        Assert.Equal(initialPublicRev + 3, processingPublic.Revision);

        var processingPeer = Assert.Single(recorder.TargetedCalls);
        Assert.Equal("processing", processingPeer.Activity.State);
        Assert.True(processingPeer.Activity.Revision > reconnectPeer.Activity.Revision);
        Assert.Equal(initialPublicRev + 3, Assert.Single(tracker.GetSnapshot(meetingId, thirdPartyId)).Revision);
        Assert.Equal(processingPeer.Activity.Revision, Assert.Single(tracker.GetSnapshot(meetingId, peerId)).Revision);
    }

    private sealed class RecordingNotifier : IAgentActivityNotifier
    {
        public List<AgentActivityDto> Events { get; } = [];
        public List<AgentActivityDto> PublicBroadcasts { get; } = [];
        public List<(AgentActivityDto Activity, IReadOnlySet<Guid> Participants)> TargetedCalls { get; } = [];

        public void Clear()
        {
            Events.Clear();
            PublicBroadcasts.Clear();
            TargetedCalls.Clear();
        }

        public Task NotifyAsync(AgentActivityDto activity, bool notifyPresence = false, CancellationToken cancellationToken = default)
        {
            Events.Add(activity);
            if (string.Equals(activity.Scope, AgentActivityTracker.PrivateScope, StringComparison.Ordinal) && activity.PeerParticipantId is Guid peerId)
                TargetedCalls.Add((activity, new HashSet<Guid> { activity.ParticipantId, peerId }));
            else
                PublicBroadcasts.Add(activity);
            return Task.CompletedTask;
        }

        public Task NotifyParticipantsAsync(AgentActivityDto activity, IReadOnlySet<Guid> participantIds, CancellationToken cancellationToken = default)
        {
            Events.Add(activity);
            TargetedCalls.Add((activity, participantIds));
            return Task.CompletedTask;
        }

        public Task NotifyPublicAndPrivateAsync(AgentActivityDto publicActivity, AgentActivityDto privateActivity, IReadOnlySet<Guid> privateParticipantIds, CancellationToken cancellationToken = default)
        {
            Events.Add(publicActivity);
            PublicBroadcasts.Add(publicActivity);
            TargetedCalls.Add((privateActivity, privateParticipantIds));
            return Task.CompletedTask;
        }
    }
}
