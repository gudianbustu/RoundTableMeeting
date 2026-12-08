using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.AgentCollaboration;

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

}
