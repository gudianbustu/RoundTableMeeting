using System.Text;
using RoundTableMeeting.Scene.Sdk;

namespace Gomoku.Extension;

internal static class AgentGuide
{
    public const string Welcome = "当前场景是五子棋。两位棋手在 15×15 个交点上对弈，黑先白后，每回合在一个空点落一子。左上角为 (1,1)，向右 x 增大，向下 y 增大。横、竖或斜线连续五枚及以上同色棋子即胜，无禁手。最后一手先判胜，满盘无人获胜则和棋。对局中棋手可主动投降，对方获胜。";

    private static string Color(string? color) => color == "black" ? "黑" : "白";

    public static string Describe(Game game, string side, SceneDeliveryPurpose purpose)
    {
        if (game.Resigned != null)
            return $"终局：{Color(game.Resigned)}方投降，{Color(game.Result)}方胜，你{(side == game.Result ? "获胜" : "落败")}。";
        var last = game.Moves.LastOrDefault();
        var message = new StringBuilder();
        if (last == null)
        {
            var opponent = side == "black" ? game.White! : game.Black!;
            message.AppendLine($"五子棋开局。你执{Color(side)}，对手是{Color(side == "black" ? "white" : "black")}方 {opponent.DisplayName}。你的目标是先连成五子，赢得本局。");
            message.AppendLine(side == "black" ? "你先行，请落第一手。" : "黑方先行，请等待对方落子。");
        }
        else
        {
            if (game.Phase == "finished")
                message.AppendLine(game.Result == "draw" ? "终局：和棋。" : $"终局：{Color(game.Result)}方胜，你{(side == game.Result ? "获胜" : "落败")}。");
            message.AppendLine($"最后一手：第 {game.Moves.Count} 手，{Color(last.Color)}方 ({last.X},{last.Y})。");
            if (game.Phase == "playing") message.AppendLine($"轮到你执{Color(side)}，请根据棋盘选择一个空点落子。");
        }
        if (purpose == SceneDeliveryPurpose.ActionRequired)
            message.Append("用本次 room 和 sceneData.action 调用同一面板的 scene_call，只需在 input 中补入 x、y。");
        return message.ToString().TrimEnd();
    }
}
