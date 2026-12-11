using Doudizhu.Extension;
using Xunit;

namespace Doudizhu.Tests;

public class RulesTests
{
    private static int[] Cards(params int[] ranks) =>
        ranks.GroupBy(r => r).SelectMany(g => Enumerable.Range(g.Key * 4, g.Count())).ToArray();

    [Fact]
    public void ClassifiesClassicHandsAndComparesEqualShapes()
    {
        (string Name, int[] Cards)[] cases = [
            ("单张", [53]), ("对子", Cards(0,0)), ("三张", Cards(0,0,0)),
            ("三带一", Cards(0,0,0,1)), ("三带二", Cards(0,0,0,1,1)),
            ("顺子", Cards(7,8,9,10,11)), ("连对", Cards(0,0,1,1,2,2)),
            ("飞机", Cards(1,1,1,2,2,2)), ("飞机带单", Cards(1,1,1,2,2,2,5,7)),
            ("飞机带对", Cards(1,1,1,2,2,2,5,5,7,7)), ("四带二", Cards(1,1,1,1,6,7)),
            ("四带两对", Cards(1,1,1,1,6,6,7,7)), ("炸弹", Cards(1,1,1,1)), ("火箭", [52,53])
        ];
        foreach (var (name, cards) in cases) Assert.Equal(name, Combination.Parse(cards).Name);
        Assert.Throws<ArgumentException>(() => Combination.Parse(Cards(8,9,10,11,12)));
        Assert.Throws<ArgumentException>(() => Combination.Parse([3,3]));
        var pair = Combination.Parse([4,5]);
        Assert.True(pair.Beats(Combination.Parse([0,1])));
        Assert.False(pair.Beats(Combination.Parse([0])));
        Assert.True(Combination.Parse([0,1,2,3]).Beats(pair));
        Assert.True(Combination.Parse([52,53]).Beats(Combination.Parse([48,49,50,51])));
        Assert.False(Combination.Parse([52,53]).Beats(Combination.Parse([52,53])));
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void PassesRestoreLeadAndLastCardDecidesTeam(int winner)
    {
        var players = Enumerable.Range(0,3).Select(i => new Player(Guid.NewGuid(),i.ToString())).ToArray();
        var table = new Table { Seats=players, Phase="playing", Landlord=0, Turn=winner, Hands=[[0,4],[1,5],[2,6]] };
        Assert.Throws<ArgumentException>(()=>table.Pass(players[winner].Id));
        table.Play(players[winner].Id,[winner]);
        Assert.Contains("出了单张（3", table.Situation());
        table.Pass(players[(winner+1)%3].Id);
        Assert.NotNull(table.Last);
        Assert.Contains("不出，仍需压", table.Situation());
        Assert.Contains("余1张",table.Situation());
        table.Pass(players[(winner+2)%3].Id);
        Assert.Null(table.Last);
        Assert.Equal(winner, table.Turn);
        Assert.Contains("两家已过，由你重新领出", table.Situation());
        table.Play(players[winner].Id,[winner+4]);
        Assert.Equal("finished",table.Phase);
        Assert.Equal(winner == 0 ? new[]{0} : new[]{1,2}, table.Winners);
    }
}
