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

                distance = Mathf.Min(distance, hit.distance);
                found = true;
            }

            if (found)
                allowedMovement = direction * distance;

            return found;
        }
    }
}
