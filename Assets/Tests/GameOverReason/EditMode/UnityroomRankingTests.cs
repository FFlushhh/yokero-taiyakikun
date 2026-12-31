using System;
using System.Reflection;
using NUnit.Framework;
using Unityroom.Client;

public sealed class UnityroomRankingTests
{
    [TestCase(0f, 0f)]
    [TestCase(12.344f, 12.34f)]
    [TestCase(12.346f, 12.35f)]
    [TestCase(59.999f, 60f)]
    [TestCase(180f, 180f)]
    [SetCulture("fr-FR")]
    public void CreateRequest_UsesDisplayedSecondsOnFirstBoard(float seconds, float expected)
    {
        Type ranking = Type.GetType("UnityroomRanking, Assembly-CSharp", true);
        var method = ranking.GetMethod("CreateRequest", BindingFlags.NonPublic | BindingFlags.Static);
        var request = (SendScoreRequest)method.Invoke(null, new object[] { seconds });

        Assert.That(request.ScoreboardId, Is.EqualTo(1));
        Assert.That(request.Score, Is.EqualTo(expected));
    }
}
