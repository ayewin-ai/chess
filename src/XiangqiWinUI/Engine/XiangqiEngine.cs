using System.Text;

namespace XiangqiWinUI.Engine;

/// <summary>
/// 中國象棋規則引擎。直接對應網頁版 js/engine.js 的邏輯，只做語言轉換，規則本身未變更。
/// 棋盤座標：row 0-9（0=黑方底線, 9=紅方底線），col 0-8（左至右）。
/// 棋子代碼：K/A/E/H/R/C/P，大寫=紅方，小寫=黑方。
/// FEN：10 列以 '/' 分隔（由黑方底線列到紅方底線列），數字代表連續空格數，
///      結尾以空白分隔的字母 'w'（紅方走）或 'b'（黑方走）表示輪走方。
/// </summary>
public enum Side
{
    Red,
    Black,
}

public readonly record struct Square(int R, int C);

public sealed class Move
{
    public required Square From { get; init; }
    public required Square To { get; init; }
    public char? Captured { get; set; }
}

public readonly record struct ParsedGame(char?[][] Board, Side Side);

public static class XiangqiEngine
{
    public const string StartFen = "rheakaehr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RHEAKAEHR w";

    private static readonly (int Dr, int Dc)[] OrthogonalDirs =
    {
        (-1, 0), (1, 0), (0, -1), (0, 1),
    };

    private static readonly (int Dr, int Dc)[] DiagonalDirs =
    {
        (-1, -1), (-1, 1), (1, -1), (1, 1),
    };

    private static readonly (int Dr, int Dc)[] ElephantDirs =
    {
        (-2, -2), (-2, 2), (2, -2), (2, 2),
    };

    private static readonly (int Dr, int Dc)[] HorseSteps =
    {
        (-2, -1), (-2, 1), (-1, -2), (-1, 2),
        (1, -2), (1, 2), (2, -1), (2, 1),
    };

    public static Side Opponent(Side side) => side == Side.Red ? Side.Black : Side.Red;

    public static Side PieceColor(char p) => char.IsUpper(p) ? Side.Red : Side.Black;

    public static char PieceType(char p) => char.ToUpperInvariant(p);

    public static bool InBounds(int r, int c) => r is >= 0 and <= 9 && c is >= 0 and <= 8;

    public static bool InPalace(int r, int c, Side color)
    {
        if (c is < 3 or > 5) return false;
        return color == Side.Red ? r is >= 7 and <= 9 : r is >= 0 and <= 2;
    }

    /// <summary>true if row r is still within the piece's own half (has not crossed the river)</summary>
    public static bool InOwnHalf(int r, Side color) => color == Side.Red ? r >= 5 : r <= 4;

    public static char?[][] CloneBoard(char?[][] board)
    {
        var copy = new char?[board.Length][];
        for (int r = 0; r < board.Length; r++)
        {
            copy[r] = (char?[])board[r].Clone();
        }
        return copy;
    }

    public static ParsedGame ParseFen(string fen)
    {
        var parts = fen.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var placement = parts[0];
        var sideChar = parts.Length > 1 ? parts[1] : "w";
        var rows = placement.Split('/');
        if (rows.Length != 10)
        {
            throw new FormatException($"Invalid FEN: expected 10 rows, got {rows.Length}");
        }

        var board = new char?[10][];
        for (int r = 0; r < 10; r++)
        {
            var row = new List<char?>(9);
            foreach (var ch in rows[r])
            {
                if (ch is >= '0' and <= '9')
                {
                    int n = ch - '0';
                    for (int i = 0; i < n; i++) row.Add(null);
                }
                else
                {
                    row.Add(ch);
                }
            }
            if (row.Count != 9)
            {
                throw new FormatException($"Invalid FEN row length: {rows[r]}");
            }
            board[r] = row.ToArray();
        }

        var side = sideChar == "b" ? Side.Black : Side.Red;
        return new ParsedGame(board, side);
    }

    public static string BoardToFen(char?[][] board, Side side)
    {
        var sb = new StringBuilder();
        for (int r = 0; r < 10; r++)
        {
            int empties = 0;
            foreach (var cell in board[r])
            {
                if (cell is null)
                {
                    empties++;
                }
                else
                {
                    if (empties > 0) { sb.Append(empties); empties = 0; }
                    sb.Append(cell.Value);
                }
            }
            if (empties > 0) sb.Append(empties);
            if (r < 9) sb.Append('/');
        }
        sb.Append(' ').Append(side == Side.Red ? 'w' : 'b');
        return sb.ToString();
    }

    public static ParsedGame InitialGame() => ParseFen(StartFen);

    public static Square? FindGeneral(char?[][] board, Side color)
    {
        char target = color == Side.Red ? 'K' : 'k';
        for (int r = 0; r <= 9; r++)
        {
            for (int c = 0; c <= 8; c++)
            {
                if (board[r][c] == target) return new Square(r, c);
            }
        }
        return null;
    }

    /// <summary>
    /// Pseudo-legal destinations for the piece at (r,c). Does not check for
    /// self-check; that is filtered later in GetLegalMoves.
    /// </summary>
    public static List<Move> MovesForPiece(char?[][] board, int r, int c)
    {
        var moves = new List<Move>();
        var p = board[r][c];
        if (p is null) return moves;
        var color = PieceColor(p.Value);
        var type = PieceType(p.Value);

        void TryAdd(int nr, int nc)
        {
            if (!InBounds(nr, nc)) return;
            var dest = board[nr][nc];
            if (dest is null || PieceColor(dest.Value) != color)
            {
                moves.Add(new Move { From = new Square(r, c), To = new Square(nr, nc) });
            }
        }

        switch (type)
        {
            case 'K':
                foreach (var (dr, dc) in OrthogonalDirs)
                {
                    int nr = r + dr, nc = c + dc;
                    if (InPalace(nr, nc, color)) TryAdd(nr, nc);
                }
                break;

            case 'A':
                foreach (var (dr, dc) in DiagonalDirs)
                {
                    int nr = r + dr, nc = c + dc;
                    if (InPalace(nr, nc, color)) TryAdd(nr, nc);
                }
                break;

            case 'E':
                foreach (var (dr, dc) in ElephantDirs)
                {
                    int nr = r + dr, nc = c + dc;
                    int er = r + dr / 2, ec = c + dc / 2;
                    if (!InBounds(nr, nc) || !InOwnHalf(nr, color)) continue;
                    if (board[er][ec] is not null) continue; // 塞象眼
                    TryAdd(nr, nc);
                }
                break;

            case 'H':
                foreach (var (dr, dc) in HorseSteps)
                {
                    int nr = r + dr, nc = c + dc;
                    if (!InBounds(nr, nc)) continue;
                    int legR = Math.Abs(dr) == 2 ? r + dr / 2 : r;
                    int legC = Math.Abs(dc) == 2 ? c + dc / 2 : c;
                    if (board[legR][legC] is not null) continue; // 蹩馬腿
                    TryAdd(nr, nc);
                }
                break;

            case 'R':
                foreach (var (dr, dc) in OrthogonalDirs)
                {
                    int nr = r + dr, nc = c + dc;
                    while (InBounds(nr, nc))
                    {
                        var dest = board[nr][nc];
                        if (dest is null)
                        {
                            moves.Add(new Move { From = new Square(r, c), To = new Square(nr, nc) });
                        }
                        else
                        {
                            if (PieceColor(dest.Value) != color)
                            {
                                moves.Add(new Move { From = new Square(r, c), To = new Square(nr, nc) });
                            }
                            break;
                        }
                        nr += dr; nc += dc;
                    }
                }
                break;

            case 'C':
                foreach (var (dr, dc) in OrthogonalDirs)
                {
                    int nr = r + dr, nc = c + dc;
                    bool screenFound = false;
                    while (InBounds(nr, nc))
                    {
                        var dest = board[nr][nc];
                        if (!screenFound)
                        {
                            if (dest is null)
                            {
                                moves.Add(new Move { From = new Square(r, c), To = new Square(nr, nc) });
                            }
                            else
                            {
                                screenFound = true;
                            }
                        }
                        else if (dest is not null)
                        {
                            if (PieceColor(dest.Value) != color)
                            {
                                moves.Add(new Move { From = new Square(r, c), To = new Square(nr, nc) });
                            }
                            break;
                        }
                        nr += dr; nc += dc;
                    }
                }
                break;

            case 'P':
                int forwardDr = color == Side.Red ? -1 : 1;
                TryAdd(r + forwardDr, c);
                if (!InOwnHalf(r, color))
                {
                    TryAdd(r, c - 1);
                    TryAdd(r, c + 1);
                }
                break;
        }

        return moves;
    }

    public static List<Move> AllPseudoMoves(char?[][] board, Side side)
    {
        var moves = new List<Move>();
        for (int r = 0; r <= 9; r++)
        {
            for (int c = 0; c <= 8; c++)
            {
                var p = board[r][c];
                if (p is not null && PieceColor(p.Value) == side)
                {
                    moves.AddRange(MovesForPiece(board, r, c));
                }
            }
        }
        return moves;
    }

    public static bool IsAttacked(char?[][] board, int r, int c, Side bySide)
    {
        foreach (var m in AllPseudoMoves(board, bySide))
        {
            if (m.To.R == r && m.To.C == c) return true;
        }
        return false;
    }

    public static bool GeneralsFacing(char?[][] board)
    {
        var redPos = FindGeneral(board, Side.Red);
        var blackPos = FindGeneral(board, Side.Black);
        if (redPos is null || blackPos is null || redPos.Value.C != blackPos.Value.C) return false;
        int minR = Math.Min(redPos.Value.R, blackPos.Value.R);
        int maxR = Math.Max(redPos.Value.R, blackPos.Value.R);
        for (int r = minR + 1; r < maxR; r++)
        {
            if (board[r][redPos.Value.C] is not null) return false;
        }
        return true;
    }

    public static bool IsInCheck(char?[][] board, Side side)
    {
        var pos = FindGeneral(board, side);
        if (pos is null) return false; // should not happen in a valid game
        if (IsAttacked(board, pos.Value.R, pos.Value.C, Opponent(side))) return true;
        if (GeneralsFacing(board)) return true;
        return false;
    }

    public static char?[][] ApplyMove(char?[][] board, Move move)
    {
        var nb = CloneBoard(board);
        var p = nb[move.From.R][move.From.C];
        nb[move.To.R][move.To.C] = p;
        nb[move.From.R][move.From.C] = null;
        return nb;
    }

    public static List<Move> GetLegalMoves(char?[][] board, Side side)
    {
        var pseudo = AllPseudoMoves(board, side);
        var legal = new List<Move>();
        foreach (var m in pseudo)
        {
            var nb = ApplyMove(board, m);
            if (!IsInCheck(nb, side))
            {
                m.Captured = board[m.To.R][m.To.C];
                legal.Add(m);
            }
        }
        return legal;
    }

    public static List<Move> GetLegalMovesFrom(char?[][] board, Side side, int r, int c)
    {
        return GetLegalMoves(board, side).Where(m => m.From.R == r && m.From.C == c).ToList();
    }

    /// <summary>No legal moves = the side to move loses (困毙/被將死), no stalemate-draw in Xiangqi.</summary>
    public static bool IsGameOver(char?[][] board, Side side) => GetLegalMoves(board, side).Count == 0;

    private static readonly Dictionary<char, string> RedPieceNames = new()
    {
        ['K'] = "帥", ['A'] = "仕", ['E'] = "相", ['H'] = "傌", ['R'] = "俥", ['C'] = "炮", ['P'] = "兵",
    };

    private static readonly Dictionary<char, string> BlackPieceNames = new()
    {
        ['K'] = "將", ['A'] = "士", ['E'] = "象", ['H'] = "馬", ['R'] = "車", ['C'] = "砲", ['P'] = "卒",
    };

    public static string PieceName(char? p)
    {
        if (p is null) return string.Empty;
        var color = PieceColor(p.Value);
        var type = PieceType(p.Value);
        return (color == Side.Red ? RedPieceNames : BlackPieceNames)[type];
    }
}
