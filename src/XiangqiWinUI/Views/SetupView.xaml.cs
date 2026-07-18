using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using XiangqiWinUI.Engine;

namespace XiangqiWinUI.Views;

/// <summary>對應網頁版 index.html 的 #setup-screen。純畫面元件，實際遊戲流程邏輯在 MainWindow。</summary>
public sealed partial class SetupView : UserControl
{
    public event EventHandler? StartGameRequested;
    public event EventHandler? StartEndgameRequested;
    public event EventHandler? ImportRequested;

    public SetupView()
    {
        this.InitializeComponent();
    }

    public Side SelectedColor => ColorRedRadio.IsChecked == true ? Side.Red : Side.Black;

    public bool FirstIsPlayer => FirstPlayerRadio.IsChecked == true;

    public bool TimerEnabled
    {
        get => TimerEnabledCheckBox.IsChecked == true;
        set => TimerEnabledCheckBox.IsChecked = value;
    }

    public int TimerSeconds
    {
        get => Math.Max(5, (int)(double.IsNaN(TimerSecondsBox.Value) ? 30 : TimerSecondsBox.Value));
        set => TimerSecondsBox.Value = value;
    }

    private void OnStartGameClick(object sender, RoutedEventArgs e) => StartGameRequested?.Invoke(this, EventArgs.Empty);

    private void OnStartEndgameClick(object sender, RoutedEventArgs e) => StartEndgameRequested?.Invoke(this, EventArgs.Empty);

    private void OnImportClick(object sender, RoutedEventArgs e) => ImportRequested?.Invoke(this, EventArgs.Empty);
}
