using Microsoft.UI.Xaml;

namespace XiangqiWinUI.Services;

/// <summary>每步限時計時器。對應網頁版 js/timer.js，用 DispatcherTimer 取代 setInterval。</summary>
public sealed class MoveTimerService
{
    private readonly DispatcherTimer _timer = new();

    public int TotalSeconds { get; set; } = 30;
    public int Remaining { get; private set; }
    public Action<int>? OnTick { get; set; }
    public Action? OnTimeout { get; set; }

    public MoveTimerService()
    {
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) => HandleTick();
    }

    private void HandleTick()
    {
        Remaining -= 1;
        if (Remaining <= 0)
        {
            OnTick?.Invoke(0);
            Stop();
            OnTimeout?.Invoke();
        }
        else
        {
            OnTick?.Invoke(Remaining);
        }
    }

    public void Start()
    {
        Stop();
        Remaining = TotalSeconds;
        OnTick?.Invoke(Remaining);
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    public void Reset() => Remaining = TotalSeconds;
}
