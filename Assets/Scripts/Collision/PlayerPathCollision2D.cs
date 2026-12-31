using System.Collections.Generic;
using UnityEngine;

namespace Yokero.Collision
{
    public static class PlayerPathCollision2D
    {
        /// <summary>
        /// 現在のCollider形状を移動方向へCastし、
        /// 経路上にEnemyタグのColliderがあるか判定する
        ///
        /// movement: 現在位置から移動先までの変位
        /// results: 呼び出し元で再利用する結果リスト
        /// </summary>
        public static bool HitsEnemy(
            Collider2D playerCollider,
            Vector2 movement,
            List<RaycastHit2D> results)
        {
            return TryGetContactMovement(
                playerCollider, movement, results, "Enemy", out _);
        }

        // 接触点そのものではなく、Colliderの中心が進める変位を返す。
        public static bool TryGetContactMovement(
            Collider2D source,
            Vector2 movement,
            List<RaycastHit2D> results,
            string targetTag,
            out Vector2 allowedMovement)
        {
            allowedMovement = movement;
            if (source == null || results == null)
            {
                Debug.LogError(
                    "PlayerPathCollision2D: 必要な参照がありません。");
                return false;
            }

            if (!source.enabled ||
                !source.gameObject.activeInHierarchy)
                return false;

            if (movement.sqrMagnitude <= 0f)
                return false;

            // Transformの変更をPhysics2Dに反映する。
            // 現在の敵はUpdate内でTransformを直接移動させている
            Physics2D.SyncTransforms();

            ContactFilter2D filter = ContactFilter2D.noFilter;
            filter.useTriggers = true;

            results.Clear();

            float distance = movement.magnitude;
            Vector2 direction = movement / distance;
            int count = source.Cast(direction, filter, results, distance);

            // 取得順に依存せず、一番手前の対象で止める。
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = results[i];
                if (hit.collider == null || !hit.collider.CompareTag(targetTag))
                    continue;

                // Castの停止位置でも物理形状がわずかに重なることがある。
                // ヒット自体は取り消さず、移動可能な距離だけを短縮する。
                distance = Mathf.Min(distance, ContactDistance(
                    source, hit.collider, direction, hit.distance));
                found = true;
            }

            if (found)
                allowedMovement = direction * distance;

            return found;
        }

        private static float ContactDistance(
            Collider2D source, Collider2D target, Vector2 direction, float distance)
        {
            // 位置指定のDistanceは両方にRigidbody2Dが必要。静的な相手にはCast結果を使う。
            var body = source.attachedRigidbody;
            var otherBody = target.attachedRigidbody;
            if (distance <= 0f || !body || !otherBody)
                return distance;

            Vector2 start = body.position;
            float angle = body.rotation;
            Vector2 other = otherBody.position;
            float otherAngle = otherBody.rotation;

            bool Overlaps(float travel) => Physics2D.Distance(
                source, start + direction * travel, angle,
                target, other, otherAngle).isOverlapped;

            if (!Overlaps(distance))
                return distance;

            // Transformを途中で変更せず、移動経路上の非重複位置を探す。
            float safe = 0f;
            for (int i = 0; i < 16 && distance - safe > 0.00025f; i++)
            {
                float mid = (safe + distance) * 0.5f;
                if (Overlaps(mid))
                    distance = mid;
                else
                    safe = mid;
            }
            return safe;
        }
    }
}
