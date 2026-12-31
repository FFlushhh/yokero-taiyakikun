// 判定や難易度を変えるときは版を上げ、以前の順位と混ぜない。
internal static class ScoreKeys
{
    private const string Version = "V4_";
    internal const string LastTime = Version + "LastSurvivalTime";
    internal const string RankingPrefix = Version + "Rank";
}
