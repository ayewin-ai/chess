using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using XiangqiWinUI.Engine;

namespace XiangqiWinUI.Controls;

/// <summary>棋盤要渲染的內容，對應網頁版 js/ui.js 的 render(model) 參數。</summary>
public sealed class BoardRenderModel
{
    public required char?[][] Board { get; init; }
    public Square? Selected { get; init; }
    public IReadOnlyList<Square>? LegalTargets { get; init; }
    public Move? LastMove { get; init; }
    public Side? InCheckSide { get; init; }
}

/// <summary>
/// 棋盤繪製與點擊互動控制項。對應網頁版 js/ui.js 的棋盤部分：
/// 用 XAML Canvas 動態產生線條/棋子取代原本的 SVG innerHTML 重繪。
/// 本控制項只負責畫圖與回報點擊格子，不含任何遊戲規則邏輯（規則邏輯在 GameView 裡）。
/// </summary>
public sealed partial class BoardControl : UserControl
{
    private const double Cell = 60;
    private const double BoardMargin = 44;
    private const double PieceR = 26;

    public event EventHandler<Square>? CellTapped;

    public BoardControl()
    {
        this.InitializeComponent();
    }

    private static Point Pos(int r, int c) => new(BoardMargin + c * Cell, BoardMargin + r * Cell);

    private static Square? NearestCell(double x, double y)
    {
        int c = (int)Math.Round((x - BoardMargin) / Cell);
        int r = (int)Math.Round((y - BoardMargin) / Cell);
        if (r < 0 || r > 9 || c < 0 || c > 8) return null;
        return new Square(r, c);
    }

    private void OnCanvasTapped(object sender, TappedRoutedEventArgs e)
    {
        var p = e.GetPosition(RootCanvas);
        var cell = NearestCell(p.X, p.Y);
        if (cell is not null) CellTapped?.Invoke(this, cell.Value);
    }

    public void Render(BoardRenderModel model)
    {
        RootCanvas.Children.Clear();

        DrawGrid();
        DrawPalaceDiagonals();
        DrawRiverText();

        if (model.LastMove is not null)
        {
            DrawLastMoveMark(model.LastMove.From);
            DrawLastMoveMark(model.LastMove.To);
        }

        if (model.LegalTargets is not null)
        {
            foreach (var t in model.LegalTargets)
            {
                bool occupied = model.Board[t.R][t.C] is not null;
                if (occupied) DrawCaptureTarget(t); else DrawMoveTarget(t);
            }
        }

        for (int r = 0; r <= 9; r++)
        {
            for (int c = 0; c <= 8; c++)
            {
                var p = model.Board[r][c];
                if (p is null) continue;
                bool selected = model.Selected is { } sel && sel.R == r && sel.C == c;
                DrawPiece(p.Value, r, c, selected);
            }
        }

        if (model.InCheckSide is { } side)
        {
            var kp = XiangqiEngine.FindGeneral(model.Board, side);
            if (kp is not null) DrawCheckMark(kp.Value);
        }
    }

    private void AddLine(double x1, double y1, double x2, double y2)
    {
        var line = new Line
        {
            X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
            Stroke = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["LineBrush"],
            StrokeThickness = 1.5,
        };
        RootCanvas.Children.Add(line);
    }

    private void DrawGrid()
    {
        // 橫線：全寬、連續
        for (int r = 0; r <= 9; r++)
        {
            var y = Pos(r, 0).Y;
            AddLine(BoardMargin, y, BoardMargin + 8 * Cell, y);
        }
        // 直線：邊界兩欄整條貫通；中間欄位在楚河漢界處斷開
        for (int c = 0; c <= 8; c++)
        {
            var x = Pos(0, c).X;
            if (c == 0 || c == 8)
            {
                AddLine(x, BoardMargin, x, BoardMargin + 9 * Cell);
            }
            else
            {
                AddLine(x, BoardMargin, x, Pos(4, 0).Y);
                AddLine(x, Pos(5, 0).Y, x, BoardMargin + 9 * Cell);
            }
        }
    }

    private void DrawPalaceDiagonals()
    {
        var bp1 = Pos(0, 3); var bp2 = Pos(2, 5); var bp3 = Pos(0, 5); var bp4 = Pos(2, 3);
        AddLine(bp1.X, bp1.Y, bp2.X, bp2.Y);
        AddLine(bp3.X, bp3.Y, bp4.X, bp4.Y);
        var rp1 = Pos(7, 3); var rp2 = Pos(9, 5); var rp3 = Pos(7, 5); var rp4 = Pos(9, 3);
        AddLine(rp1.X, rp1.Y, rp2.X, rp2.Y);
        AddLine(rp3.X, rp3.Y, rp4.X, rp4.Y);
    }

    private void DrawRiverText()
    {
        double riverY = (Pos(4, 0).Y + Pos(5, 0).Y) / 2;
        AddRiverText("楚 河", BoardMargin + 2 * Cell, riverY);
        AddRiverText("漢 界", BoardMargin + 6 * Cell, riverY);
    }

    private void AddRiverText(string text, double centerX, double centerY)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 26,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["LineBrush"],
            Opacity = 0.75,
            FontFamily = new FontFamily("DFKai-SB, KaiTi, Microsoft JhengHei, Microsoft YaHei, Segoe UI"),
        };
        tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(tb, centerX - tb.DesiredSize.Width / 2);
        Canvas.SetTop(tb, centerY - tb.DesiredSize.Height / 2);
        RootCanvas.Children.Add(tb);
    }

    private static RadialGradientBrush CreatePieceFaceBrush()
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.35, 0.3),
            GradientOrigin = new Point(0.35, 0.3),
            RadiusX = 0.75,
            RadiusY = 0.75,
        };
        brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(255, 0xFA, 0xF1, 0xD8), Offset = 0.0 });
        brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(255, 0xE8, 0xD3, 0xA0), Offset = 0.7 });
        brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(255, 0xC9, 0xAB, 0x73), Offset = 1.0 });
        return brush;
    }

    private void DrawPiece(char piece, int r, int c, bool selected)
    {
        var pos = Pos(r, c);
        var color = XiangqiEngine.PieceColor(piece);
        var name = XiangqiEngine.PieceName(piece);

        var disc = new Ellipse
        {
            Width = PieceR * 2,
            Height = PieceR * 2,
            Fill = CreatePieceFaceBrush(),
            Stroke = selected
                ? (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["GoldBrush"]
                : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["WoodDarkBrush"],
            StrokeThickness = selected ? 3.5 : 2,
        };
        Canvas.SetLeft(disc, pos.X - PieceR);
        Canvas.SetTop(disc, pos.Y - PieceR);
        RootCanvas.Children.Add(disc);

        var ring = new Ellipse
        {
            Width = (PieceR - 4) * 2,
            Height = (PieceR - 4) * 2,
            Stroke = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["WoodDarkBrush"],
            StrokeThickness = 1,
            Opacity = 0.6,
        };
        Canvas.SetLeft(ring, pos.X - (PieceR - 4));
        Canvas.SetTop(ring, pos.Y - (PieceR - 4));
        RootCanvas.Children.Add(ring);

        var text = new TextBlock
        {
            Text = name,
            FontSize = 24,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontFamily = new FontFamily("DFKai-SB, KaiTi, Microsoft JhengHei, Microsoft YaHei, Segoe UI"),
            Foreground = color == Side.Red
                ? (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["RedInkBrush"]
                : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["BlackInkBrush"],
        };
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(text, pos.X - text.DesiredSize.Width / 2);
        Canvas.SetTop(text, pos.Y - text.DesiredSize.Height / 2);
        RootCanvas.Children.Add(text);
    }

    private void DrawMoveTarget(Square sq)
    {
        var pos = Pos(sq.R, sq.C);
        var dot = new Ellipse
        {
            Width = 14,
            Height = 14,
            Fill = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["GoldBrush"],
            Opacity = 0.65,
        };
        Canvas.SetLeft(dot, pos.X - 7);
        Canvas.SetTop(dot, pos.Y - 7);
        RootCanvas.Children.Add(dot);
    }

    private void DrawCaptureTarget(Square sq)
    {
        var pos = Pos(sq.R, sq.C);
        double r = PieceR + 4;
        var ring = new Ellipse
        {
            Width = r * 2,
            Height = r * 2,
            Stroke = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["RedInkBrush"],
            StrokeThickness = 3,
            StrokeDashArray = new Microsoft.UI.Xaml.Media.DoubleCollection { 4, 3 },
            Opacity = 0.75,
        };
        Canvas.SetLeft(ring, pos.X - r);
        Canvas.SetTop(ring, pos.Y - r);
        RootCanvas.Children.Add(ring);
    }

    private void DrawLastMoveMark(Square sq)
    {
        var pos = Pos(sq.R, sq.C);
        double half = PieceR + 3;
        var rect = new Rectangle
        {
            Width = half * 2,
            Height = half * 2,
            Stroke = new SolidColorBrush(Color.FromArgb(255, 0x2F, 0x6F, 0x2F)),
            StrokeThickness = 2,
            Opacity = 0.55,
            RadiusX = 6,
            RadiusY = 6,
        };
        Canvas.SetLeft(rect, pos.X - half);
        Canvas.SetTop(rect, pos.Y - half);
        RootCanvas.Children.Add(rect);
    }

    private void DrawCheckMark(Square sq)
    {
        var pos = Pos(sq.R, sq.C);
        double r = PieceR + 6;
        var ring = new Ellipse
        {
            Width = r * 2,
            Height = r * 2,
            Stroke = new SolidColorBrush(Color.FromArgb(255, 0xC8, 0x1E, 0x1E)),
            StrokeThickness = 3,
            Opacity = 0.85,
        };
        Canvas.SetLeft(ring, pos.X - r);
        Canvas.SetTop(ring, pos.Y - r);
        RootCanvas.Children.Add(ring);
    }
}
