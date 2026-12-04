using RoundTableMeeting.RealtimeChat;

namespace RoundTableMeeting.IntegrationTests;

public sealed class MeetingPresenceRegistryTests
{
    [Fact]
    public void ClosingOnePageKeepsOtherPagesAndAbortingOneMemberPreservesOtherMembers()
    {
        var registry = new MeetingPresenceRegistry();
        var meeting = Guid.NewGuid();
        var member = Guid.NewGuid();
        var other = Guid.NewGuid();
        var aborted = new List<string>();
        Assert.True(registry.Register("one", meeting, member, () => aborted.Add("one")));
        Assert.False(registry.Register("two", meeting, member, () => aborted.Add("two")));
        Assert.True(registry.Register("other", meeting, other, () => aborted.Add("other")));
        Assert.False(registry.UnregisterImmediately("one")!.Value.BecameOffline);
        Assert.Contains(member, registry.GetOnline(meeting));
        registry.AbortParticipant(meeting, member);
        Assert.Equal(["two"], aborted);
        Assert.Equal([other], registry.GetOnline(meeting));
    }
}
