/*
 * 【テスト対象】本番Prefabと判定作成ツール
 * 【目的】設計図から独立に固定した面積・頂点列と、全姿勢の余白を照合する。
 */
using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class EnemyHitboxTests
{
    [Test]
    public void BothPaths_AreInsideEveryFrame()
    {
        Type.GetType("EnemyHitboxAuthoring, Assembly-CSharp-Editor", true)
            .GetMethod("Validate").Invoke(null, null);
    }

    [TestCase("Enemy", "N01", 3.5f, 936.63717f, 23, 25429, -5235602998142784945L)]
    [TestCase("LargeEnemyReverse", "F02", 6.2f, 1548.8968f, 30, 83955, -8850747304647149540L)]
    public void Root_HasOneApprovedPath(string prefab, string id, float scale, float ppu,
        int count, int twiceArea, long expected)
    {
        var root = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{prefab}.prefab");
        Assert.That(root.CompareTag("Enemy"), Is.True);
        Assert.That(root.layer, Is.Zero);
        Assert.That(root.transform.localScale, Is.EqualTo(new Vector3(scale, scale, 1)));
        var renderer = root.GetComponent<SpriteRenderer>();
        Assert.That(renderer.enabled && !renderer.flipX && !renderer.flipY, Is.True);
        Assert.That(renderer.sortingOrder, Is.EqualTo(1));
        Assert.That(renderer.sortingLayerID, Is.Zero);
        Assert.That(renderer.drawMode, Is.EqualTo(SpriteDrawMode.Simple));
        var animator = root.GetComponent<Animator>();
        Assert.That(animator.enabled && !animator.applyRootMotion, Is.True);
        Assert.That(animator.cullingMode, Is.EqualTo(AnimatorCullingMode.AlwaysAnimate));
        Assert.That(animator.updateMode, Is.EqualTo(AnimatorUpdateMode.Normal));
        Assert.That(AssetDatabase.GetAssetPath(animator.runtimeAnimatorController),
            Is.EqualTo($"Assets/Animations/Enemies/{id}/Shark_{id}.controller"));
        Assert.That(root.GetComponent<Rigidbody2D>().bodyType, Is.EqualTo(RigidbodyType2D.Kinematic));
        var polygon = (PolygonCollider2D)root.GetComponentsInChildren<Collider2D>(true).Single(c => c.enabled);
        if (id == "N01") Assert.That(root.GetComponent<CapsuleCollider2D>().enabled, Is.False);
        using var visual = new SerializedObject(root.GetComponent("EnemySwimVisual"));
        Assert.That(visual.FindProperty("species").enumValueIndex, Is.EqualTo(id == "N01" ? 0 : 1));
        Assert.That(visual.FindProperty("animator").objectReferenceValue, Is.EqualTo(animator));
        Assert.That(visual.FindProperty("hitbox").objectReferenceValue, Is.EqualTo(polygon));
        var path = polygon.points;
        Assert.That(path.Length, Is.EqualTo(count));
        long hash = 17;
        float area = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 a = path[i] * ppu, b = path[(i + 1) % count] * ppu;
            area += a.y * b.x - a.x * b.y;
            hash = unchecked(hash * 31 + Mathf.RoundToInt(a.x));
            hash = unchecked(hash * 31 + Mathf.RoundToInt(a.y));
        }
        Assert.That(hash, Is.EqualTo(expected));
        Assert.That(area, Is.EqualTo((float)twiceArea).Within(0.1f));
    }
}
