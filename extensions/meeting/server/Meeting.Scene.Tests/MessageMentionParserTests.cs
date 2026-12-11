using RoundTableMeeting.RoomChat.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.RoomChat.Application.RealtimeChat;

namespace Meeting.Scene.Application.Tests;

public sealed class MessageMentionParserTests
{
    private readonly MessageMentionParser parser = new();

    [Fact]
    public void SelectedMemberPreservesBothOccurrences()
    {
        var analyst = new MentionParticipant(Guid.NewGuid(), "分析", "分析");
        var reviewer = new MentionParticipant(Guid.NewGuid(), "分析师", "分析师");
        Assert.Empty(parser.Parse("@分析师，@分析师", [analyst, reviewer]));
        var result = parser.Parse("@分析师，@分析师", [analyst, reviewer], [new(reviewer.Id,0,4),new(reviewer.Id,5,4)]);
        Assert.Equal(2, result.Count);
        Assert.All(result, item => Assert.Equal(reviewer.Id, item.ParticipantId));
        Assert.Equal([0, 5], result.Select(item => item.StartOffset));
    }

    [Fact]
    public void ValidCandidateIsAcceptedAndInvalidTargetDoesNotReceiveAMention()
    {
        var participant = new MentionParticipant(Guid.NewGuid(), "AI Reviewer", "AI REVIEWER");
        var valid = parser.Parse("@AI Reviewer", [participant], [new MentionCandidateDto(participant.Id, 0, 12)]);
        var invalid = parser.Parse("@AI Reviewer", [participant], [new MentionCandidateDto(Guid.NewGuid(), 0, 12)]);
        Assert.Single(valid);
        Assert.Empty(invalid);
        Assert.Equal(participant.Id, valid[0].ParticipantId);
    }
}
