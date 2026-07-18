using XiangqiWinUI.Engine;

int failures = 0;

void Check(string name, bool condition)
{
    if (condition)
    {
        Console.WriteLine($"PASS  {name}");
    }
    else
    {
        Console.WriteLine($"FAIL  {name}");
        failures++;
    }
}

// 1. 初始局面佈局正確
{
    var game = XiangqiEngine.InitialGame();
    var rows = string.Join("\n", game.Board.Select(row => new string(row.Select(c => c ?? '.').ToArray())));
    Console.WriteLine(rows);
    Check("initial side is Red", game.Side == Side.Red);
    Check("initial FEN round-trip", XiangqiEngine.BoardToFen(game.Board, game.Side) == XiangqiEngine.StartFen);
}

// 2. 蹩馬腿
{
    var game = XiangqiEngine.ParseFen("9/9/9/9/9/9/4P4/4H4/9/4K4 w");
    var moves = XiangqiEngine.MovesForPiece(game.Board, 7, 4);
    Check("horse leg blocked (no move to row5)", !moves.Any(m => m.To.R == 5 && (m.To.C == 3 || m.To.C == 5)));
}

// 3. 塞象眼（只擋一個方向，另一方向仍可走）— 象在(7,4)，堵住(6,3)這個象眼只影響去(5,2)這一步
{
    var game = XiangqiEngine.ParseFen("9/9/9/9/9/9/3P5/4E4/9/4K4 w");
    var moves = XiangqiEngine.MovesForPiece(game.Board, 7, 4);
    Check("elephant eye blocked to (5,2)", !moves.Any(m => m.To.R == 5 && m.To.C == 2));
    Check("elephant open to (5,6)", moves.Any(m => m.To.R == 5 && m.To.C == 6));
    Check("elephant open to (9,2)", moves.Any(m => m.To.R == 9 && m.To.C == 2));
    Check("elephant open to (9,6)", moves.Any(m => m.To.R == 9 && m.To.C == 6));
}

// 4. 飛將（將帥照面）非法走法過濾
{
    var game = XiangqiEngine.ParseFen("4k4/9/9/9/4R4/9/9/9/9/4K4 w");
    var legal = XiangqiEngine.GetLegalMoves(game.Board, Side.Red);
    bool exposesFace = legal.Any(m => m.From.R == 4 && m.From.C == 4 && m.To.C != 4);
    bool staysOnColumn = legal.Any(m => m.From.R == 4 && m.From.C == 4 && m.To.C == 4);
    Check("rook sideways off column is illegal (would expose facing)", !exposesFace);
    Check("rook staying on column is legal", staysOnColumn);
}

// 5. 炮架吃子（隔一子吃對方棋子）
{
    var game = XiangqiEngine.InitialGame();
    var moves = XiangqiEngine.MovesForPiece(game.Board, 7, 1); // red cannon
    Check("cannon can jump-capture black horse via screen", moves.Any(m => m.To.R == 0 && m.To.C == 1));
}

// 6. 過河兵可橫走，未過河只能直走
{
    var game = XiangqiEngine.ParseFen("9/9/4P4/9/9/9/9/9/9/4K4 w"); // pawn at row2 (crossed)
    var moves = XiangqiEngine.MovesForPiece(game.Board, 2, 4);
    Check("crossed pawn has 3 moves (fwd+2 sideways)", moves.Count == 3);

    var game2 = XiangqiEngine.ParseFen("9/9/9/9/9/9/4P4/9/9/4K4 w"); // pawn at row6 (not crossed, red home half)
    var moves2 = XiangqiEngine.MovesForPiece(game2.Board, 6, 4);
    Check("uncrossed pawn has 1 move (fwd only)", moves2.Count == 1);
}

// 7. AI 迴歸測試：開局不該選擇「炮借己方炮架吃對方馬，隨後被車吃回」這種虧本交易
//    （網頁版曾經因為沒有 quiescence search 而犯這個錯，port 過來後必須確認沒有復發）
{
    var game = XiangqiEngine.InitialGame();
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var mv = XiangqiAi.FindBestMove(game.Board, game.Side, 1500, 6);
    sw.Stop();
    Console.WriteLine($"AI opening move: {mv?.From} -> {mv?.To} (captured={mv?.Captured}) in {sw.ElapsedMilliseconds}ms");
    bool isBadCannonSac = mv is not null && mv.From.R == 7 && mv.From.C == 1 && mv.To.R == 0 && mv.To.C == 1;
    Check("AI avoids the known bad opening cannon-sac", !isBadCannonSac);
    Check("AI opening move completes within time budget", sw.ElapsedMilliseconds < 3000);
}

// 8. 100 局殘局資料驗證：每局都能被引擎解析、雙方各恰好一位將帥、且輪走方有合法走法
{
    int bad = 0;
    Check("endgame count is 100", Endgames.All.Count == 100);
    foreach (var e in Endgames.All)
    {
        try
        {
            var game = XiangqiEngine.ParseFen(e.Fen);
            var legal = XiangqiEngine.GetLegalMoves(game.Board, game.Side);
            if (legal.Count == 0)
            {
                Console.WriteLine($"  BAD (no legal moves): {e.Id} {e.Name}");
                bad++;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  BAD (parse error): {e.Id} {e.Name} - {ex.Message}");
            bad++;
        }
    }
    Check("all 100 endgame FENs are valid and playable", bad == 0);
}

Console.WriteLine();
Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : $"{failures} TEST(S) FAILED");
Environment.Exit(failures == 0 ? 0 : 1);
