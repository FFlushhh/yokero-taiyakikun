/*
 * BackgroundTestUtility.cs
 *
 * 【利用対象】
 * SeamlessBackgroundScrollerTests
 * BackgroundDimmingTests
 *
 * 【目的】
 * 背景関連のPlay Modeテストで使用する共通処理を集約し、
 * テストコードの重複を削減するとともに、
 * 可読性および保守性を向上させる。
 *
 * 【主な機能】
 * - リフレクションによるコンポーネント型の取得
 * - リフレクションによるフィールドの取得および設定
 * - リフレクションによるメソッドの呼び出し
 * - テスト用QuadおよびMeshRendererの生成
 * - テスト用マテリアルの生成
 * - 色成分の許容誤差を考慮した比較
 * - タイル寸法および許容誤差の共通定義
 *
 * 【利用方式】
 * Play Modeテスト用共通ユーティリティ
 */

using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

internal static class BackgroundTestUtility
{
    private const BindingFlags MemberFlags =
        BindingFlags.Instance |
        BindingFlags.Public |
        BindingFlags.NonPublic;

    public const float Tolerance = 0.001f;
    public const float TileWidth = 40f / 3f;
    public const float TileHeight = 10f;

    public static Type GetComponentType(string typeName)
    {
        Type type = Type.GetType(
            $"{typeName}, Assembly-CSharp");

        Assert.That(type, Is.Not.Null,
            $"{typeName}が見つかりません。");

        return type;
    }

    public static T GetField<T>(
        Component target,
        string fieldName)
    {
        return (T)FindField(target, fieldName)
            .GetValue(target);
    }

    public static void SetField(
        Component target,
        string fieldName,
        object value)
    {
        FindField(target, fieldName)
            .SetValue(target, value);
    }

    public static object Invoke(
        Component target,
        string methodName,
        params object[] arguments)
    {
        MethodInfo method = target.GetType()
            .GetMethod(methodName, MemberFlags);

        Assert.That(method, Is.Not.Null,
            $"{methodName}が見つかりません。");

        return method.Invoke(target, arguments);
    }

    public static MeshRenderer CreateTile(
        Transform parent,
        string tileName,
        Vector3 localPosition,
        Material material)
    {
        GameObject tile = GameObject.CreatePrimitive(
            PrimitiveType.Quad);

        tile.name = tileName;

        tile.transform.SetParent(parent, false);
        tile.transform.localPosition = localPosition;
        tile.transform.localRotation = Quaternion.identity;
        tile.transform.localScale = Vector3.one;

        Collider collider = tile.GetComponent<Collider>();

        if (collider != null)
        {
            UnityEngine.Object.DestroyImmediate(collider);
        }

        MeshRenderer renderer =
            tile.GetComponent<MeshRenderer>();

        renderer.sharedMaterial = material;

        return renderer;
    }

    public static Material CreateMaterial(Color color)
    {
        Shader shader = Shader.Find(
            "Universal Render Pipeline/Unlit");

        Assert.That(shader, Is.Not.Null,
            "テスト用のURP Unlit Shaderが見つかりません。");

        Material material = new Material(shader);
        material.SetColor("_BaseColor", color);

        return material;
    }

    public static void AssertColor(
        Color actual,
        Color expected)
    {
        Assert.That(actual.r,
            Is.EqualTo(expected.r).Within(Tolerance));

        Assert.That(actual.g,
            Is.EqualTo(expected.g).Within(Tolerance));

        Assert.That(actual.b,
            Is.EqualTo(expected.b).Within(Tolerance));

        Assert.That(actual.a,
            Is.EqualTo(expected.a).Within(Tolerance));
    }

    private static FieldInfo FindField(
        Component target,
        string fieldName)
    {
        FieldInfo field = target.GetType()
            .GetField(fieldName, MemberFlags);

        Assert.That(field, Is.Not.Null,
            $"{fieldName}が見つかりません。");

        return field;
    }
}
