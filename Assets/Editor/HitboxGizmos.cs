using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// GameビューのGizmosをオンにすると、選択していない敵も含めて有効な判定だけを表示する。
internal static class HitboxGizmos
{
    private static readonly List<Vector2> Path = new List<Vector2>(48);

    [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
    private static void DrawPlayer(PlayerController player, GizmoType _)
    {
        DrawBody(player, Color.cyan);
    }

    [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
    private static void DrawEnemy(EnemySwimVisual enemy, GizmoType _)
    {
        DrawBody(enemy, new Color(1f, 0.25f, 0.35f));
    }

    private static void DrawBody(Component owner, Color color)
    {
        if (!owner.TryGetComponent(out PolygonCollider2D polygon) || !polygon.isActiveAndEnabled)
            return;

        for (int i = 0; i < polygon.pathCount; i++)
        {
            Path.Clear();
            polygon.GetPath(i, Path);
            DrawOutline(polygon, color);
        }
    }

    private static void DrawOutline(Collider2D shape, Color color)
    {
        if (Path.Count < 2) return;
        Color previous = Gizmos.color;
        Gizmos.color = color;
        Transform root = shape.transform;
        Vector2 offset = shape.offset;
        Vector3 from = root.TransformPoint(Path[Path.Count - 1] + offset);
        foreach (Vector2 point in Path)
        {
            Vector3 to = root.TransformPoint(point + offset);
            Gizmos.DrawLine(from, to);
            from = to;
        }
        Gizmos.color = previous;
    }
}
