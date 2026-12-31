using System;
using System.Reflection;
using NUnit.Framework;
using Unityroom.Client;

public sealed class UnityroomRankingTests
{
    [TestCase(0, 0f)]
    [TestCase(1234, 12.34f)]
    [TestCase(6000, 60f)]
    [TestCase(5999, 59.99f)]
    [TestCase(18000, 180f)]
    [SetCulture("fr-FR")]
    public void CreateRequest_UsesDisplayedSecondsOnFirstBoard(int centiseconds, float expected)
    {
        Type ranking = Type.GetType("UnityroomRanking, Assembly-CSharp", true);
        var method = ranking.GetMethod("CreateRequest", BindingFlags.NonPublic | BindingFlags.Static);
        var request = (SendScoreRequest)method.Invoke(null, new object[] { centiseconds });

        Assert.That(request.ScoreboardId, Is.EqualTo(1));
        Assert.That(request.Score, Is.EqualTo(expected));
    }
}
