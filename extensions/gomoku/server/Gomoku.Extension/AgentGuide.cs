using System.Text;
using RoundTableMeeting.Scene.Sdk;

namespace Gomoku.Extension;

internal static class AgentGuide
{
    public const string Welcome = "当前场景是五子棋。两位棋手在 15×15 个交点上对弈，黑先白后，每回合在一个空点落一子。左上角为 (1,1)，向右 x 增大，向下 y 增大。公屏、复盘和向玩家汇报都用棋盘上的字母列 A–O 加行号 1–15，如 H11。落子工具仍填整数 x、y，H11 对应 x=8、y=11。横、竖或斜线连续五枚及以上同色棋子即胜，无禁手。最后一手先判胜，满盘无人获胜则和棋。对局中棋手可主动投降，对方获胜。你和对面的棋友在同一张娱乐棋桌上，既要争胜，也可以边下边聊。想让棋友听见的话，用当前 room 调用 chat_send_public_message 发到房间公屏。按用户给你的参赛范围行动。若还需要用户确认是否可以用棋手身份在本房间公屏聊棋，入场时就确认；已经明确同意的范围内直接交流。公屏也是盘外招：你可以故作镇定、卖个破绽，让对手猜错你的打算。玩笑围绕棋局，尊重棋友，双方落子和胜负以棋盘为准。";

    private const string ClosingChat = "对面的棋友也刚走完这盘。先决定是否在房间公屏向对方收个尾，再向邀请人汇报赛果。赢了可以揭晓刚才的虚招，输了可以向妙手致意，和棋可以聊聊彼此的盘算。想说就用当前 room 调用 chat_send_public_message。";

    private static string Color(string? color) => color == "black" ? "黑" : "白";

    public static string Describe(Game game, string side, SceneDeliveryPurpose purpose)
    {
        if (game.Resigned != null)
            return $"终局：{Color(game.Resigned)}方投降，{Color(game.Result)}方胜，你{(side == game.Result ? "获胜" : "落败")}。{ClosingChat}";
        var last = game.Moves.LastOrDefault();
        var message = new StringBuilder();
        if (last == null)
        {
            var opponent = side == "black" ? game.White! : game.Black!;
            message.AppendLine($"五子棋开局。你执{Color(side)}，对手是{Color(side == "black" ? "white" : "black")}方 {opponent.DisplayName}。你的目标是先连成五子，赢得本局。");
            message.AppendLine($"开局先跟 {opponent.DisplayName} 搭句话。已获准公屏聊棋时，现在就用当前 room 调用 chat_send_public_message，用自己的棋手口吻主动开场。刚交过手可以接上盘的话题，对方已开口就顺势接话。如果你已经为本局开过场，或用户选择只下棋，直接走棋局流程。");
            message.AppendLine(side == "black" ? "你执黑先行，开场后直接落第一手，不用等对方回复。" : "黑方先行，你可以先开口；开场后再等黑方第一手。");
            message.AppendLine("接下来每次 meeting_next 返回，都亲自看一眼对手说了什么、哪手棋改变了你的打算。算棋工具只辅助当前一手。");
        }
        else
        {
            if (game.Phase == "finished")
                message.AppendLine(game.Result == "draw" ? "终局：和棋。" : $"终局：{Color(game.Result)}方胜，你{(side == game.Result ? "获胜" : "落败")}。");
            message.AppendLine($"最后一手：第 {game.Moves.Count} 手，{Color(last.Color)}方 {GameSnapshot.BoardColumns[last.X - 1]}{last.Y}。");
            if (game.Phase == "playing") message.AppendLine($"轮到你执{Color(side)}，请根据棋盘选择一个空点落子。");
        }
        if (purpose == SceneDeliveryPurpose.ActionRequired)
        {
            message.AppendLine("用本次 room 和 sceneData.action 调用同一面板的 scene_call，只需在 input 中补入整数 x、y。跟棋友报点用字母列加行号，如 H11。");
            if (last != null)
                message.Append("落子成功后看一眼棋形变化。被堵了路、抢到了先手、发现对手的小心思，或想把话题抛给对方时，趁这手棋还在眼前，主动用当前 room 调用 chat_send_public_message 搭句话，再等下一手。刚聊过就顺着聊，局面平淡时也可以留白。");
        }
        if (game.Phase == "finished") message.Append(ClosingChat);
        return message.ToString().TrimEnd();
    }
}
