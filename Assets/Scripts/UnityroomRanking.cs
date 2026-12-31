using System;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;
using Unityroom.Client;

internal static class UnityroomRanking
{
    private const int ScoreboardId = 1;

    internal static async Task SendAsync(float survivalTime)
    {
        if (Application.platform != RuntimePlatform.WebGLPlayer)
            return;

        string key = Resources.Load<TextAsset>("UnityroomHmacKey")?.text.Trim();
        if (string.IsNullOrEmpty(key))
            return;

        // MainScene破棄後も送信を続け、完了または失敗時にクライアントを解放する。
        using var client = new UnityroomClient
        {
            HmacKey = key,
            Timeout = TimeSpan.FromSeconds(10),
            MaxRetries = 0
        };
        await client.Scoreboards.SendAsync(CreateRequest(survivalTime));
    }

    private static SendScoreRequest CreateRequest(float survivalTime)
    {
        // ResultManagerのF2表示と同じ丸め方にし、端末の言語設定に依存させない。
        var culture = CultureInfo.InvariantCulture;
        return new SendScoreRequest
        {
            ScoreboardId = ScoreboardId,
            Score = float.Parse(survivalTime.ToString("F2", culture), culture)
        };
    }
}
