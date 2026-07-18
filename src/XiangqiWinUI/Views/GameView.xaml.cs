using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using XiangqiWinUI.Controls;
using XiangqiWinUI.Engine;
using XiangqiWinUI.Services;

namespace XiangqiWinUI.Views;

/// <summary>對應網頁版 index.html 的 #game-screen（棋盤 + 側欄狀態/計時器/棋譜 + 操作按鈕）。</summary>
public sealed partial class GameView : UserControl
{
    public event EventHandler? UndoRequested;
    public event EventHandler? SaveRequested;
    public event EventHandler? ExportRequested;
    public event EventHandler? ImportRequested;
    public event EventHandler? RandomEndgameRequested;
    public event EventHandler? NewGameRequested;
    public event EventHandler<Square>? CellTapped;

    private static readonly SolidColorBrush UrgentBrush = new(Color.FromArgb(255, 0xC8, 0x1E, 0x1E));
    private static readonly SolidColorBrush NormalTimerBrush = (SolidColorBrush)Application.Current.Resources["BlackInkBrush"];

    public GameView()
    {
        this.InitializeComponent();
        Board.CellTapped += (s, sq) => CellTapped?.Invoke(this, sq);
    }

    public void RenderBoard(BoardRenderModel model) => Board.Render(model);

    public void SetPlayerInfo(string text) => PlayerInfoText.Text = text;

    public void SetStatusText(string text) => StatusText.Text = text;

    public void SetTimerDisplay(string text, bool urgent = false)
    {
        TimerText.Text = text;
        TimerText.Foreground = urgent ? UrgentBrush : NormalTimerBrush;
    }

    public void SetEndgameInfo(EndgameInfoDto? endgame)
    {
        if (endgame is null)
        {
            EndgameInfoBorder.Visibility = Visibility.Collapsed;
            EndgameInfoText.Text = string.Empty;
            return;
        }
        EndgameInfoBorder.Visibility = Visibility.Visible;
        EndgameInfoText.Text = $"殘局挑戰：{endgame.Name}（出自《{endgame.Source}》）";
    }

    public void SetMoveHistory(IReadOnlyList<string> moveTexts)
    {
        MoveHistoryList.Items.Clear();
        foreach (var t in moveTexts)
        {
            MoveHistoryList.Items.Add(new TextBlock { Text = t, Margin = new Thickness(0, 0, 0, 4) });
        }
    }

    private void OnUndoClick(object sender, RoutedEventArgs e) => UndoRequested?.Invoke(this, EventArgs.Empty);
    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveRequested?.Invoke(this, EventArgs.Empty);
    private void OnExportClick(object sender, RoutedEventArgs e) => ExportRequested?.Invoke(this, EventArgs.Empty);
    private void OnImportClick(object sender, RoutedEventArgs e) => ImportRequested?.Invoke(this, EventArgs.Empty);
    private void OnRandomEndgameClick(object sender, RoutedEventArgs e) => RandomEndgameRequested?.Invoke(this, EventArgs.Empty);
    private void OnNewGameClick(object sender, RoutedEventArgs e) => NewGameRequested?.Invoke(this, EventArgs.Empty);
}
