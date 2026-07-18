using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinRT.Interop;
using XiangqiWinUI.Controls;
using XiangqiWinUI.Engine;
using XiangqiWinUI.Services;

namespace XiangqiWinUI;

/// <summary>
/// 遊戲流程控制（對應網頁版 js/main.js）：串接 Engine / AI / Endgames / SaveService / MoveTimerService，
/// 並用 SetupView / GameView 兩個畫面切換取代網頁版的 #setup-screen / #game-screen 顯示切換。
/// </summary>
public sealed partial class MainWindow : Window
{
    private string _startFen = XiangqiEngine.StartFen;
    private List<Move> _moves = new();
    private Side _playerColor = Side.Red;
    private bool _timerEnabled = true;
    private int _timerSeconds = 30;
    private EndgameInfoDto? _endgame;
    private bool _hasGame;

    private Square? _selected;
    private bool _gameOver;
    private int _moveToken;
    private readonly MoveTimerService _timer;
    private DispatcherTimer? _toastTimer;

    public MainWindow()
    {
        this.InitializeComponent();
        Title = "中國象棋";

        // 預設視窗大小要能完整容納棋盤(568x628)+側欄+按鈕列，避免棋盤最下面一列被裁掉
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1000, 900));

        _timer = new MoveTimerService();

        SetupViewControl.StartGameRequested += (_, _) => StartNewGameFlow();
        SetupViewControl.StartEndgameRequested += (_, _) => StartRandomEndgameFlow();
        SetupViewControl.ImportRequested += async (_, _) => await PickAndImportFileAsync();

        GameViewControl.UndoRequested += (_, _) => Undo();
        GameViewControl.SaveRequested += (_, _) => DoManualSave();
        GameViewControl.ExportRequested += (_, _) => DoExport();
        GameViewControl.ImportRequested += async (_, _) => await PickAndImportFileAsync();
        GameViewControl.RandomEndgameRequested += (_, _) => StartRandomEndgameFlow();
        GameViewControl.NewGameRequested += async (_, _) => await ReturnToSetupScreenAsync();
        GameViewControl.CellTapped += (_, sq) => OnCellTapped(sq);

        this.Closed += OnWindowClosed;
        RootGrid.Loaded += async (_, _) => await OnStartupAsync();
    }

    // ---- 對話框（用 ContentDialog 取代網頁版的自製 modal） ----

    private async Task<bool> ShowConfirmAsync(string message, string okText = "是", string cancelText = "否")
    {
        var dialog = new ContentDialog
        {
            Content = message,
            PrimaryButtonText = okText,
            CloseButtonText = cancelText,
            XamlRoot = Content.XamlRoot,
        };
        var result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary;
    }

    private async Task ShowMessageAsync(string message, string okText = "確定")
    {
        var dialog = new ContentDialog
        {
            Content = message,
            CloseButtonText = okText,
            XamlRoot = Content.XamlRoot,
        };
        await dialog.ShowAsync();
    }

    private async Task<Side> ShowColorChoiceAsync(string message)
    {
        var dialog = new ContentDialog
        {
            Content = message,
            PrimaryButtonText = "執紅棋",
            SecondaryButtonText = "執黑棋",
            XamlRoot = Content.XamlRoot,
        };
        var result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary ? Side.Red : Side.Black;
    }

    private void ShowToast(string message)
    {
        ToastBar.Message = message;
        ToastBar.IsOpen = true;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _toastTimer.Tick += (_, _) => { ToastBar.IsOpen = false; _toastTimer!.Stop(); };
        _toastTimer.Start();
    }

    // ---- 核心狀態推演（對應 replay()） ----

    private (char?[][] Board, Side Side, Move? LastMove, bool IsRepetitionDraw) Replay()
    {
        var parsed = XiangqiEngine.ParseFen(_startFen);
        var board = parsed.Board;
        var side = parsed.Side;
        var counts = new Dictionary<string, int>();
        string Key(char?[][] b, Side s) => XiangqiEngine.BoardToFen(b, s);
        counts[Key(board, side)] = 1;
        Move? lastMove = null;
        foreach (var mv in _moves)
        {
            board = XiangqiEngine.ApplyMove(board, mv);
            side = XiangqiEngine.Opponent(side);
            lastMove = mv;
            var k = Key(board, side);
            counts[k] = counts.GetValueOrDefault(k) + 1;
        }
        bool isRepetitionDraw = counts[Key(board, side)] >= 3;
        return (board, side, lastMove, isRepetitionDraw);
    }

    private static string MoveNotation(char?[][] board, Move mv)
    {
        var p = board[mv.From.R][mv.From.C];
        var name = XiangqiEngine.PieceName(p);
        int ColTxt(int c) => 9 - c; // 簡化座標顯示，非傳統中文記譜
        return $"{name} ({9 - mv.From.R},{ColTxt(mv.From.C)}) → ({9 - mv.To.R},{ColTxt(mv.To.C)})";
    }

    private List<string> BuildMoveHistoryTexts()
    {
        var board = XiangqiEngine.ParseFen(_startFen).Board;
        var texts = new List<string>();
        foreach (var mv in _moves)
        {
            texts.Add(MoveNotation(board, mv));
            board = XiangqiEngine.ApplyMove(board, mv);
        }
        return texts;
    }

    private Side ComputerColor() => XiangqiEngine.Opponent(_playerColor);

    private GameStateDto Serializable() => new()
    {
        StartFen = _startFen,
        Moves = _moves.Select(m => new MoveDto { FromR = m.From.R, FromC = m.From.C, ToR = m.To.R, ToC = m.To.C }).ToList(),
        PlayerColor = _playerColor == Side.Red ? "r" : "b",
        TimerEnabled = _timerEnabled,
        TimerSeconds = _timerSeconds,
        Endgame = _endgame,
    };

    // ---- 計時器 ----

    private void StopTimer() => _timer.Stop();

    private void StartTimerForCurrentTurn(Side side)
    {
        if (!_timerEnabled || _gameOver)
        {
            GameViewControl.SetTimerDisplay(string.Empty);
            return;
        }
        _timer.TotalSeconds = _timerSeconds;
        _timer.OnTick = remaining =>
        {
            var who = side == _playerColor ? "你" : "電腦";
            GameViewControl.SetTimerDisplay($"{who}剩餘時間：{remaining} 秒", remaining <= 10);
        };
        _timer.OnTimeout = () => HandleTimeout(side);
        _timer.Start();
    }

    private async void HandleTimeout(Side side)
    {
        if (_gameOver) return;
        _gameOver = true;
        StopTimer();
        SaveService.Clear();
        var loser = side == _playerColor ? "你" : "電腦";
        var winner = side == _playerColor ? "電腦" : "你";
        await ShowMessageAsync($"時間到！{loser}逾時判負，{winner}獲勝。");
    }

    // ---- 畫面刷新 + 勝負/和局判定（對應 refreshUI()） ----

    private (char?[][] Board, Side Side) RefreshUi()
    {
        var (board, side, lastMove, isRepetitionDraw) = Replay();
        List<Square>? legalTargets = _selected is { } sel
            ? XiangqiEngine.GetLegalMovesFrom(board, side, sel.R, sel.C).Select(m => m.To).ToList()
            : null;
        Side? inCheck = XiangqiEngine.IsInCheck(board, side) ? side : null;

        GameViewControl.RenderBoard(new BoardRenderModel
        {
            Board = board,
            Selected = _selected,
            LegalTargets = legalTargets,
            LastMove = lastMove,
            InCheckSide = inCheck,
        });
        GameViewControl.SetMoveHistory(BuildMoveHistoryTexts());
        GameViewControl.SetEndgameInfo(_endgame);

        if (!_gameOver)
        {
            if (isRepetitionDraw)
            {
                _gameOver = true;
                StopTimer();
                SaveService.Clear();
                GameViewControl.SetStatusText("同一局面重複三次，判和局。");
                _ = ShowMessageAsync("同一局面重複三次，判為和局。（本程式僅做簡化重複局面判和，未實作完整長將/長捉規則）");
                return (board, side);
            }
            if (XiangqiEngine.IsGameOver(board, side))
            {
                _gameOver = true;
                StopTimer();
                SaveService.Clear();
                bool loserIsPlayer = side == _playerColor;
                var msg = loserIsPlayer ? "你已無棋可走，電腦獲勝。" : "電腦已無棋可走，你獲勝！";
                GameViewControl.SetStatusText(msg);
                _ = ShowMessageAsync(msg);
                return (board, side);
            }
        }

        var turnWho = side == _playerColor ? "輪到你走棋" : "電腦思考中…";
        GameViewControl.SetStatusText(inCheck is not null ? $"{turnWho}（將軍！）" : turnWho);

        return (board, side);
    }

    private static string ColorLabel(Side color) => color == Side.Red ? "紅方" : "黑方";

    private void AfterStateChange()
    {
        _selected = null;
        GameViewControl.SetPlayerInfo($"你：{ColorLabel(_playerColor)}　電腦：{ColorLabel(ComputerColor())}");
        var (board, side) = RefreshUi();
        if (_gameOver) return;

        StartTimerForCurrentTurn(side);

        if (side == ComputerColor())
        {
            StartComputerMove(board, side, _moveToken);
        }
    }

    // 電腦走棋思考放到背景執行緒跑（Task.Run），避免搜尋期間整個視窗卡住無回應
    // ——這點跟網頁版不同：JS 是單執行緒，搜尋期間分頁本身也會卡住，只是使用者比較不會注意到；
    // 原生視窗程式若在 UI 執行緒同步跑 1 秒以上的搜尋，視窗會整個沒有回應，體驗明顯更差，所以這裡特別改用背景執行緒。
    //
    // 重要：unpackaged WinUI3 應用程式預設不會自動安裝 SynchronizationContext，
    // 所以 await Task.Run(...) 之後的接續程式碼不保證回到 UI 執行緒 —— 若在背景執行緒直接
    // 操作 UI 元件（例如呼叫 GameViewControl 的方法）會丟出例外並讓整個程式當掉。
    // 因此背景運算完成後，一律用 DispatcherQueue.TryEnqueue 明確排回 UI 執行緒再更新畫面。
    private void StartComputerMove(char?[][] board, Side side, int myToken)
    {
        int budget = _timerEnabled ? Math.Max(300, Math.Min(1200, _timerSeconds * 700)) : 1200;
        _ = Task.Run(async () =>
        {
            await Task.Delay(250);
            if (myToken != _moveToken || _gameOver) return;

            var mv = XiangqiAi.FindBestMove(board, side, budget, 6);

            DispatcherQueue.TryEnqueue(() =>
            {
                if (myToken != _moveToken || _gameOver) return;
                if (mv is null) return; // 理論上不會發生，IsGameOver 已先攔截

                _moves.Add(mv);
                AfterStateChange();
            });
        });
    }

    // ---- 玩家點擊棋盤（對應 onCellClick） ----

    private void OnCellTapped(Square sq)
    {
        if (_gameOver || !_hasGame) return;
        var (board, side, _, _) = Replay();
        if (side != _playerColor) return; // 電腦思考中，忽略點擊

        var p = board[sq.R][sq.C];
        if (_selected is { } sel)
        {
            var legal = XiangqiEngine.GetLegalMovesFrom(board, side, sel.R, sel.C);
            var target = legal.FirstOrDefault(m => m.To.R == sq.R && m.To.C == sq.C);
            if (target is not null)
            {
                _moves.Add(new Move { From = sel, To = sq });
                _moveToken++;
                AfterStateChange();
                return;
            }
        }
        if (p is not null && XiangqiEngine.PieceColor(p.Value) == side)
        {
            _selected = (_selected is { } s2 && s2.R == sq.R && s2.C == sq.C) ? null : sq;
            RefreshUi();
        }
        else
        {
            _selected = null;
            RefreshUi();
        }
    }

    // ---- 開局/殘局/存讀檔/悔棋流程 ----

    private void NewGameState(string startFen, Side playerColor, bool timerEnabled, int timerSeconds, EndgameInfoDto? endgame)
    {
        _moveToken++;
        _gameOver = false;
        _selected = null;
        _startFen = startFen;
        _moves = new List<Move>();
        _playerColor = playerColor;
        _timerEnabled = timerEnabled;
        _timerSeconds = timerSeconds;
        _endgame = endgame;
        _hasGame = true;

        SetupViewControl.Visibility = Visibility.Collapsed;
        GameViewControl.Visibility = Visibility.Visible;
        AfterStateChange();
    }

    private async Task ConfirmDiscardIfNeeded()
    {
        if (_hasGame && !_gameOver && _moves.Count > 0)
        {
            bool doSave = await ShowConfirmAsync("是否先儲存目前對局？", "儲存", "不儲存");
            if (doSave) DoManualSave();
        }
    }

    private void DoManualSave()
    {
        if (!_hasGame) return;
        SaveService.Save(Serializable());
        ShowToast("已儲存對局");
    }

    private async void DoExport()
    {
        if (!_hasGame)
        {
            await ShowMessageAsync("目前沒有進行中的對局可以匯出。");
            return;
        }
        var picker = new Windows.Storage.Pickers.FileSavePicker();
        picker.SuggestedFileName = $"xiangqi-save-{DateTime.Now:yyyyMMdd-HHmmss}";
        picker.FileTypeChoices.Add("JSON 存檔", new List<string> { ".json" });
        picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary;
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

        var file = await picker.PickSaveFileAsync();
        if (file is null) return;

        SaveService.ExportToFile(Serializable(), file.Path);
        ShowToast("已匯出存檔檔案");
    }

    private async Task PickAndImportFileAsync()
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(".json");
        picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary;
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        await HandleImportFileAsync(file.Path);
    }

    // 依序重新驗證每一步都是引擎認可的合法走法，避免載入被竄改或損毀的檔案
    private static void VerifyMovesLegal(string startFen, List<Move> moves)
    {
        var parsed = XiangqiEngine.ParseFen(startFen);
        var board = parsed.Board;
        var side = parsed.Side;
        foreach (var mv in moves)
        {
            var legal = XiangqiEngine.GetLegalMovesFrom(board, side, mv.From.R, mv.From.C);
            var found = legal.FirstOrDefault(m => m.To.R == mv.To.R && m.To.C == mv.To.C);
            if (found is null) throw new InvalidOperationException("走棋紀錄包含不合法的走法");
            board = XiangqiEngine.ApplyMove(board, mv);
            side = XiangqiEngine.Opponent(side);
        }
    }

    private async Task HandleImportFileAsync(string path)
    {
        GameStateDto? data;
        try
        {
            data = SaveService.ImportFromFile(path);
        }
        catch
        {
            await ShowMessageAsync("讀取檔案失敗，請確認這是本程式匯出的存檔 JSON 檔。");
            return;
        }

        if (data is null || string.IsNullOrEmpty(data.StartFen) || (data.PlayerColor != "r" && data.PlayerColor != "b"))
        {
            await ShowMessageAsync("這個檔案的格式看起來不是本程式的存檔。");
            return;
        }

        var moves = data.Moves
            .Select(m => new Move { From = new Square(m.FromR, m.FromC), To = new Square(m.ToR, m.ToC) })
            .ToList();
        try
        {
            VerifyMovesLegal(data.StartFen, moves);
        }
        catch (Exception ex)
        {
            await ShowMessageAsync($"存檔內容有誤，無法載入（{ex.Message}）。");
            return;
        }

        await ConfirmDiscardIfNeeded();
        _moveToken++;
        _gameOver = false;
        _selected = null;
        _startFen = data.StartFen;
        _moves = moves;
        _playerColor = data.PlayerColor == "r" ? Side.Red : Side.Black;
        _timerEnabled = data.TimerEnabled;
        _timerSeconds = data.TimerSeconds <= 0 ? 30 : data.TimerSeconds;
        _endgame = data.Endgame;
        _hasGame = true;

        SetupViewControl.TimerEnabled = _timerEnabled;
        SetupViewControl.TimerSeconds = _timerSeconds;
        SetupViewControl.Visibility = Visibility.Collapsed;
        GameViewControl.Visibility = Visibility.Visible;
        AfterStateChange();
        ShowToast("已匯入存檔");
    }

    private async void StartNewGameFlow()
    {
        await ConfirmDiscardIfNeeded();
        var color = SetupViewControl.SelectedColor;
        bool firstIsPlayer = SetupViewControl.FirstIsPlayer;
        bool timerEnabled = SetupViewControl.TimerEnabled;
        int timerSeconds = SetupViewControl.TimerSeconds;

        // 標準開局棋盤排列固定不變；「誰先下」與「執何色」皆為使用者自由選擇，
        // 因此以此組合決定「開局第一手」該由哪個顏色走，而非強制紅方永遠先手。
        var placement = XiangqiEngine.StartFen.Split(' ')[0];
        var firstMoverColor = firstIsPlayer ? color : XiangqiEngine.Opponent(color);
        var startFen = placement + " " + (firstMoverColor == Side.Red ? "w" : "b");

        NewGameState(startFen, color, timerEnabled, timerSeconds, null);
    }

    private async void StartRandomEndgameFlow()
    {
        await ConfirmDiscardIfNeeded();
        var entry = Engine.Endgames.PickRandom();
        var color = await ShowColorChoiceAsync($"隨機殘局：《{entry.Name}》（出自《{entry.Source}》）\n請選擇你要執哪一方棋子：");
        bool timerEnabled = SetupViewControl.TimerEnabled;
        int timerSeconds = SetupViewControl.TimerSeconds;

        // 殘局的先手方由棋譜本身的 FEN 決定（本資料集皆為紅先），
        // 玩家只需選擇要執哪一方棋子，先後手自然由此推定。
        NewGameState(entry.Fen, color, timerEnabled, timerSeconds,
            new EndgameInfoDto { Id = entry.Id, Name = entry.Name, Source = entry.Source });
    }

    private void Undo()
    {
        if (!_hasGame || _gameOver || _moves.Count == 0) return;
        _moveToken++; // 取消任何進行中的電腦思考
        do
        {
            _moves.RemoveAt(_moves.Count - 1);
        } while (_moves.Count > 0 && Replay().Side != _playerColor);
        AfterStateChange();
    }

    private async Task ReturnToSetupScreenAsync()
    {
        await ConfirmDiscardIfNeeded();
        _hasGame = false;
        _gameOver = true;
        StopTimer();
        GameViewControl.Visibility = Visibility.Collapsed;
        SetupViewControl.Visibility = Visibility.Visible;
    }

    // ---- 啟動 / 關閉 ----

    private async Task OnStartupAsync()
    {
        if (!SaveService.HasSave()) return;

        bool yes = await ShowConfirmAsync("偵測到上次未完成的對局，是否要讀取？", "讀取", "不用了");
        if (yes)
        {
            var saved = SaveService.Load();
            if (saved is not null)
            {
                LoadFromSaveDto(saved);
                return;
            }
        }
        SaveService.Clear();
    }

    private void LoadFromSaveDto(GameStateDto saved)
    {
        _moveToken++;
        _gameOver = false;
        _selected = null;
        _startFen = saved.StartFen;
        _moves = saved.Moves.Select(m => new Move { From = new Square(m.FromR, m.FromC), To = new Square(m.ToR, m.ToC) }).ToList();
        _playerColor = saved.PlayerColor == "r" ? Side.Red : Side.Black;
        _timerEnabled = saved.TimerEnabled;
        _timerSeconds = saved.TimerSeconds <= 0 ? 30 : saved.TimerSeconds;
        _endgame = saved.Endgame;
        _hasGame = true;

        SetupViewControl.TimerEnabled = _timerEnabled;
        SetupViewControl.TimerSeconds = _timerSeconds;
        SetupViewControl.Visibility = Visibility.Collapsed;
        GameViewControl.Visibility = Visibility.Visible;
        AfterStateChange();
    }

    // 視窗關閉時靜默自動存檔（對應網頁版的 beforeunload 自動存檔）
    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        if (_hasGame && !_gameOver && _moves.Count > 0)
        {
            SaveService.Save(Serializable());
        }
    }
}
