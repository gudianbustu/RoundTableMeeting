using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Tests;

public sealed class AgentCollaborationSourceTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(9007199254740991)]
    public void BoundaryAcceptsBothInclusiveLimits(long sequence)
    {
        var meeting = Guid.NewGuid();
        var boundary = AgentCollaborationBoundary.Create(meeting, sequence);
        Assert.Equal(meeting, boundary.MeetingId);
        Assert.NotEqual(Guid.Empty, boundary.ID);
        Assert.Equal(sequence, boundary.AgentTriggerStartSequence);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(9007199254740992)]
    public void BoundaryRejectsOutOfRangeSequence(long sequence)
        => Assert.Throws<ArgumentOutOfRangeException>(() => AgentCollaborationBoundary.Create(Guid.NewGuid(), sequence));

    [Fact]
    public void BoundaryRequiresMeeting()
        => Assert.Throws<ArgumentException>(() => AgentCollaborationBoundary.Create(Guid.Empty));
}
