namespace XiangqiWinUI.Engine;

/// <summary>
/// 電腦對手：negamax + alpha-beta + 迭代加深（有思考時間上限）+ 靜態搜尋(quiescence)。
/// 直接對應網頁版 js/ai.js（含修正過地平線效應的 quiescence search 版本），只做語言轉換。
/// 評估函式為簡化版（子力價值 + 過河兵加成 + 機動性 + 將軍加成），屬於休閒強度，並非職業級引擎。
/// </summary>
public static class XiangqiAi
{
    private static readonly Dictionary<char, int> Values = new()
    {
        ['K'] = 10000, ['R'] = 900, ['C'] = 450, ['H'] = 400, ['A'] = 200, ['E'] = 200, ['P'] = 100,
    };

    private const int PawnCrossedBonus = 100; // 過河卒/兵额外價值
    private const int QuiesceMaxDepth = 6;

    private sealed class TimeUpException : Exception
    {
    }

    private sealed class NodeCounter
    {
        public int N;
    }

    private static int MaterialAndPositionScore(char?[][] board, Side side)
    {
        int score = 0;
        for (int r = 0; r <= 9; r++)
        {
            for (int c = 0; c <= 8; c++)
            {
                var p = board[r][c];
                if (p is null) continue;
                var color = XiangqiEngine.PieceColor(p.Value);
                var type = XiangqiEngine.PieceType(p.Value);
                int val = Values[type];
                if (type == 'P' && !XiangqiEngine.InOwnHalf(r, color)) val += PawnCrossedBonus;
                // 輕微置中加成：車馬炮越靠近中路價值略高
                if (type is 'H' or 'C' or 'R')
                {
                    val += (4 - Math.Abs(4 - c)) * 2;
                }
                score += color == side ? val : -val;
            }
        }
        return score;
    }

    public static int Evaluate(char?[][] board, Side side)
    {
        int score = MaterialAndPositionScore(board, side);
        // 機動性：擬合法走法數量（不含將軍過濾，較快）
        int myMoves = XiangqiEngine.AllPseudoMoves(board, side).Count;
        int oppMoves = XiangqiEngine.AllPseudoMoves(board, XiangqiEngine.Opponent(side)).Count;
        score += (myMoves - oppMoves) * 2;
        if (XiangqiEngine.IsInCheck(board, side)) score -= 40;
        if (XiangqiEngine.IsInCheck(board, XiangqiEngine.Opponent(side))) score += 40;
        return score;
    }

    private static List<Move> OrderMoves(List<Move> moves)
    {
        var copy = new List<Move>(moves);
        copy.Sort((a, b) =>
        {
            int av = a.Captured is { } ac ? Values.GetValueOrDefault(XiangqiEngine.PieceType(ac)) : 0;
            int bv = b.Captured is { } bc ? Values.GetValueOrDefault(XiangqiEngine.PieceType(bc)) : 0;
            return bv - av;
        });
        return copy;
    }

    // 靜態搜尋：在葉節點只延伸「吃子」走法直到局面平靜，避免地平線效應
    // （例如：搜尋深度剛好停在「吃了對方一子」卻看不到下一步被對方吃回的後續交換）。
    private static int Quiescence(char?[][] board, Side side, int alpha, int beta, long deadline, NodeCounter nodeCounter, int qdepth)
    {
        nodeCounter.N++;
        if ((nodeCounter.N & 511) == 0 && Environment.TickCount64 > deadline) throw new TimeUpException();

        int standPat = Evaluate(board, side);
        if (standPat >= beta) return beta;
        if (standPat > alpha) alpha = standPat;
        if (qdepth <= 0) return alpha;

        var captures = XiangqiEngine.GetLegalMoves(board, side).Where(m => m.Captured is not null).ToList();
        var ordered = OrderMoves(captures);
        foreach (var m in ordered)
        {
            var nb = XiangqiEngine.ApplyMove(board, m);
            int score = -Quiescence(nb, XiangqiEngine.Opponent(side), -beta, -alpha, deadline, nodeCounter, qdepth - 1);
            if (score >= beta) return beta;
            if (score > alpha) alpha = score;
        }
        return alpha;
    }

    private static int Negamax(char?[][] board, Side side, int depth, int alpha, int beta, long deadline, NodeCounter nodeCounter)
    {
        nodeCounter.N++;
        if ((nodeCounter.N & 511) == 0 && Environment.TickCount64 > deadline) throw new TimeUpException();

        var moves = XiangqiEngine.GetLegalMoves(board, side);
        if (moves.Count == 0)
        {
            // 無棋可走 = 判負（困毙/被將死），對「side」而言是最壞結果
            return -100000 - depth;
        }
        if (depth == 0)
        {
            return Quiescence(board, side, alpha, beta, deadline, nodeCounter, QuiesceMaxDepth);
        }

        var ordered = OrderMoves(moves);
        int best = int.MinValue;
        foreach (var m in ordered)
        {
            var nb = XiangqiEngine.ApplyMove(board, m);
            int val = -Negamax(nb, XiangqiEngine.Opponent(side), depth - 1, -beta, -alpha, deadline, nodeCounter);
            if (val > best) best = val;
            if (best > alpha) alpha = best;
            if (alpha >= beta) break; // alpha-beta 剪枝
        }
        return best;
    }

    /// <summary>找出最佳走法。timeBudgetMs 為思考時間上限（毫秒），maxDepth 為安全上限深度。</summary>
    public static Move? FindBestMove(char?[][] board, Side side, int timeBudgetMs = 1200, int maxDepth = 6)
    {
        long deadline = Environment.TickCount64 + timeBudgetMs;
        var legalMoves = XiangqiEngine.GetLegalMoves(board, side);
        if (legalMoves.Count == 0) return null;
        if (legalMoves.Count == 1) return legalMoves[0];

        Move bestMove = legalMoves[0];
        var nodeCounter = new NodeCounter();

        for (int depth = 1; depth <= maxDepth; depth++)
        {
            int alpha = int.MinValue / 2;
            int beta = int.MaxValue / 2;
            Move? currentBest = null;
            int currentBestVal = int.MinValue;
            try
            {
                var ordered = OrderMoves(legalMoves);
                foreach (var m in ordered)
                {
                    var nb = XiangqiEngine.ApplyMove(board, m);
                    int val = -Negamax(nb, XiangqiEngine.Opponent(side), depth - 1, -beta, -alpha, deadline, nodeCounter);
                    if (val > currentBestVal)
                    {
                        currentBestVal = val;
                        currentBest = m;
                    }
                    if (val > alpha) alpha = val;
                }
            }
            catch (TimeUpException)
            {
                break; // 用上一輪深度完成的結果
            }
            if (currentBest is not null) bestMove = currentBest;
            if (Environment.TickCount64 > deadline) break;
        }
        return bestMove;
    }
}
