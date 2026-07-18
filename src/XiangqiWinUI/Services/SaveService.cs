using System.Text.Json;
using System.Text.Json.Serialization;

namespace XiangqiWinUI.Services;

public sealed class MoveDto
{
    public int FromR { get; set; }
    public int FromC { get; set; }
    public int ToR { get; set; }
    public int ToC { get; set; }
}

public sealed class EndgameInfoDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
}

public sealed class GameStateDto
{
    public string StartFen { get; set; } = "";
    public List<MoveDto> Moves { get; set; } = new();
    public string PlayerColor { get; set; } = "r"; // "r" 或 "b"
    public bool TimerEnabled { get; set; }
    public int TimerSeconds { get; set; } = 30;
    public EndgameInfoDto? Endgame { get; set; }
    public long SavedAt { get; set; }
}

/// <summary>
/// 存檔 / 自動存檔 / 匯出入。對應網頁版 js/storage.js，但網頁版用瀏覽器 localStorage，
/// 這裡改成一般檔案，存在 %LOCALAPPDATA%\XiangqiWinUI\save.json
/// （unpackaged 部署模式不能可靠使用 Windows.Storage.ApplicationData，因為那需要套件身分）。
/// </summary>
public static class SaveService
{
    private static readonly string SaveDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XiangqiWinUI");

    private static readonly string SaveFilePath = Path.Combine(SaveDir, "save.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static bool HasSave() => File.Exists(SaveFilePath);

    public static bool Save(GameStateDto state)
    {
        try
        {
            Directory.CreateDirectory(SaveDir);
            state.SavedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            File.WriteAllText(SaveFilePath, JsonSerializer.Serialize(state, JsonOptions));
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static GameStateDto? Load()
    {
        try
        {
            if (!File.Exists(SaveFilePath)) return null;
            return JsonSerializer.Deserialize<GameStateDto>(File.ReadAllText(SaveFilePath), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static void Clear()
    {
        try
        {
            if (File.Exists(SaveFilePath)) File.Delete(SaveFilePath);
        }
        catch
        {
            // 忽略刪除失敗（例如檔案被其他程序鎖住），不影響繼續遊戲
        }
    }

    /// <summary>匯出成可搬移/備份的獨立 .json 檔案（不同於本機自動存檔位置）。</summary>
    public static void ExportToFile(GameStateDto state, string filePath)
    {
        state.SavedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        File.WriteAllText(filePath, JsonSerializer.Serialize(state, JsonOptions));
    }

    public static GameStateDto? ImportFromFile(string filePath)
    {
        return JsonSerializer.Deserialize<GameStateDto>(File.ReadAllText(filePath), JsonOptions);
    }
}
