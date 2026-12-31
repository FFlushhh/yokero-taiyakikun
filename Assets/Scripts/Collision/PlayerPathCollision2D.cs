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
            return CastMovement(source, movement, results, targetTag, out allowedMovement, false);
        }

        private static bool CastMovement(Collider2D source, Vector2 movement,
            List<RaycastHit2D> results, string targetTag, out Vector2 allowedMovement, bool staticOnly)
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
            // Castが返す距離は、Distanceで初めて重なる距離よりわずかに長い。
            // 終点付近の候補も拾い、実際の移動範囲内で触れるものだけを採用する。
            float probeDistance = distance + 2f * Physics2D.defaultContactOffset;
            int count = source.Cast(direction, filter, results, probeDistance);

            // 取得順に依存せず、一番手前の対象で止める。
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = results[i];
                if (hit.collider == null || !hit.collider.CompareTag(targetTag))
                    continue;

                if (staticOnly && hit.collider.attachedRigidbody) continue;

                float contact = ContactDistance(source, hit.collider, direction, hit.distance, distance);
                if (contact > distance) continue;
                distance = contact;
                found = true;
            }

            if (found)
                allowedMovement = direction * distance;

            return found;
        }

        // 自機と敵がそれぞれ保持する。直進中は従来のCastを使い、旋回中は
        // 時刻tでの位置と角度を一緒に評価する。実際のTransformは判定中に動かさない。
        public sealed class MotionSweep
        {
            private readonly List<RaycastHit2D> _hits = new List<RaycastHit2D>(16);
            private readonly List<Collider2D> _nearby = new List<Collider2D>(16);

            public bool TryGetContact(Collider2D source, Vector2 movement, float targetAngle,
                string targetTag, out float fraction)
            {
                fraction = 1f;
                if (!source || !source.isActiveAndEnabled) return false;

                float startAngle = source.transform.eulerAngles.z;
                float turn = Mathf.DeltaAngle(startAngle, targetAngle);
                if (Mathf.Abs(turn) < 0.0001f)
                {
                    if (!TryGetContactMovement(source, movement, _hits, targetTag, out var travel))
                        return false;
                    fraction = travel.magnitude / movement.magnitude;
                    return true;
                }

                Physics2D.SyncTransforms();
                Vector2 start = source.transform.position;
                Bounds bounds = source.bounds;
                float radius = Vector2.Distance(bounds.center, start) + bounds.extents.magnitude;
                float maxTravel = movement.magnitude + radius * Mathf.Abs(turn) * Mathf.Deg2Rad;
                Vector2 size = new Vector2(Mathf.Abs(movement.x), Mathf.Abs(movement.y))
                    + Vector2.one * (2f * radius);
                var filter = ContactFilter2D.noFilter;
                filter.useTriggers = true;
                int count = Physics2D.OverlapBox(start + movement * 0.5f, size, 0f, filter, _nearby);

                bool found = false;
                bool hasStaticTarget = false;
                for (int i = 0; i < count; ++i)
                {
                    var other = _nearby[i];
                    if (!other.CompareTag(targetTag)) continue;
                    // 本編の両ルートはKinematic。静的な相手への位置指定Distanceは使えない。
                    var body = other.attachedRigidbody;
                    if (!body)
                    {
                        hasStaticTarget = true;
                        continue;
                    }

                    Vector2 pos = body.position;
                    float angle = body.rotation;
                    float t = 0f;
                    while (t <= fraction)
                    {
                        float gap = Physics2D.Distance(source, start + movement * t, startAngle + turn * t,
                            other, pos, angle).distance;
                        // 最速の頂点でも現在の隙間を越えない刻み。許容差は1080pで約0.02px。
                        if (gap <= 0.0002f)
                        {
                            fraction = t;
                            found = true;
                            break;
                        }
                        float next = t + gap / maxTravel;
                        if (next <= t) break;
                        t = next;
                    }
                }
                // 静的な対象が混在しても、上で検査した回転中の相手を直進Castで再判定しない。
                if (hasStaticTarget && CastMovement(source, movement, _hits, targetTag,
                        out var straight, staticOnly: true))
                {
                    fraction = Mathf.Min(fraction, straight.magnitude / movement.magnitude);
                    found = true;
                }
                return found;
            }
        }

        private static float ContactDistance(
            Collider2D source, Collider2D target, Vector2 direction, float distance, float limit)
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

            // 探索用に延ばした区間だけで当たる相手には反応しない。
            float end = Mathf.Min(distance, limit);
            if (!Overlaps(end))
                return distance;
            distance = end;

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
