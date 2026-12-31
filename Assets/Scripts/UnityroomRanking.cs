using System;
using System.Threading.Tasks;
using UnityEngine;
using Unityroom.Client;

internal static class UnityroomRanking
{
    private const int ScoreboardId = 1;

    internal static async Task SendAsync(int centiseconds)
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
        await client.Scoreboards.SendAsync(CreateRequest(centiseconds));
    }

    private static SendScoreRequest CreateRequest(int centiseconds)
    {
        return new SendScoreRequest
        {
            ScoreboardId = ScoreboardId,
            Score = centiseconds / 100f
        };
    }
}
