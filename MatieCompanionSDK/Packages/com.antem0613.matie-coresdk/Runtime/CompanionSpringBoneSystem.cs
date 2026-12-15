using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 揺れモノの計算（DesktopAgent の spec/sdk.md §2.7）。アプリ・SDK のプレビュー・エミュレーターで同じものを使う。
    /// 計算は VRM 1.0 の SpringBone と同じ方式（関節の先端の位置を慣性・初めの向きへ戻る力・重力で動かし、長さを保ち、コライダーから押し出す）。
    /// 関節の向きはアニメーションを無視し、初めの姿勢を基準に揺れだけで決める。
    /// <para>
    /// ルートの回転と拡大率の変化は揺れにしない（歩くときの ±90 度の回転や拡大率の変更で揺れが破綻しないように、先端の位置もいっしょに回す）。
    /// ルートの移動は揺れになる。ビルドではウィンドウを動かしてもキャラクターは Unity の中で動かないので、その分は <see cref="Step"/> の windowShift で渡す
    /// </para>
    /// </summary>
    public class CompanionSpringBoneSystem
    {
        /// <summary>1 回の計算で進める時間の上限（秒）。止まっていたあとに大きく飛ばないように</summary>
        public const float MaxDeltaTime = 1f / 20f;

        class Collider
        {
            public Transform transform;
            public CompanionSpringBoneColliderShape shape;
            public Vector3 offset;
            public Vector3 tail;
            public float radius;
        }

        class Joint
        {
            public Transform transform;
            public Transform tail;
            public Quaternion initialLocalRotation;
            /// <summary>関節のローカル座標での、先端までのベクトル（初めの姿勢）</summary>
            public Vector3 localTail;
            public CompanionSpringJointData settings;
            public Vector3 currentTail;
            public Vector3 prevTail;
        }

        class Spring
        {
            public float windowForce;
            public List<Joint> joints = new List<Joint>();
            public List<Collider> colliders = new List<Collider>();
        }

        readonly Transform _root;
        readonly List<Spring> _springs = new List<Spring>();
        Vector3 _lastRootPosition;
        Quaternion _lastRootRotation;
        float _lastRootScale;

        public Transform Root => _root;

        /// <summary>揺れる関節の数（先端を除く）</summary>
        public int JointCount
        {
            get
            {
                int count = 0;
                foreach (var spring in _springs) count += spring.joints.Count;
                return count;
            }
        }

        CompanionSpringBoneSystem(Transform root)
        {
            _root = root;
        }

        /// <summary>
        /// データから組み立てる。パスで見つからないオブジェクトは無視し、warnings に足す（null なら足さない）。
        /// 関節の今の姿勢を初めの姿勢にする
        /// </summary>
        public static CompanionSpringBoneSystem Build(Transform root, CompanionSpringBoneData data, List<string> warnings = null)
        {
            var system = new CompanionSpringBoneSystem(root);
            if (root == null || data == null || data.springs == null) return system;

            var groups = new List<List<Collider>>();
            if (data.colliderGroups != null)
            {
                foreach (var group in data.colliderGroups)
                {
                    var colliders = new List<Collider>();
                    if (group?.colliders != null)
                    {
                        foreach (var collider in group.colliders)
                        {
                            if (collider == null) continue;
                            var target = Find(root, collider.path, "collider", warnings);
                            if (target == null) continue;
                            colliders.Add(new Collider
                            {
                                transform = target,
                                shape = collider.shape,
                                offset = collider.offset,
                                tail = collider.tail,
                                radius = collider.radius,
                            });
                        }
                    }
                    groups.Add(colliders);
                }
            }

            foreach (var springData in data.springs)
            {
                if (springData?.joints == null) continue;

                var spring = new Spring { windowForce = springData.windowForce };
                var transforms = new List<(Transform transform, CompanionSpringJointData settings)>();
                foreach (var jointData in springData.joints)
                {
                    if (jointData == null) continue;
                    var target = Find(root, jointData.path, $"spring '{springData.name}'", warnings);
                    if (target != null) transforms.Add((target, jointData));
                }

                for (int i = 0; i + 1 < transforms.Count; i++)
                {
                    var (transform, settings) = transforms[i];
                    var tail = transforms[i + 1].transform;
                    var localTail = transform.InverseTransformPoint(tail.position);
                    if (localTail.sqrMagnitude < 1e-12f) continue;

                    spring.joints.Add(new Joint
                    {
                        transform = transform,
                        tail = tail,
                        initialLocalRotation = transform.localRotation,
                        localTail = localTail,
                        settings = settings,
                        currentTail = tail.position,
                        prevTail = tail.position,
                    });
                }

                if (springData.colliderGroups != null)
                {
                    foreach (int index in springData.colliderGroups)
                    {
                        if (index >= 0 && index < groups.Count) spring.colliders.AddRange(groups[index]);
                        else warnings?.Add($"spring '{springData.name}': collider group {index} does not exist");
                    }
                }

                if (spring.joints.Count > 0) system._springs.Add(spring);
            }

            system.CaptureRoot();
            return system;
        }

        static Transform Find(Transform root, string path, string owner, List<string> warnings)
        {
            var target = CompanionObjectPath.Find(root, path);
            if (target == null) warnings?.Add($"{owner}: '{path}' was not found");
            return target;
        }

        void CaptureRoot()
        {
            if (_root == null) return;
            _lastRootPosition = _root.position;
            _lastRootRotation = _root.rotation;
            _lastRootScale = RootScale;
        }

        float RootScale => _root != null ? Mathf.Abs(_root.lossyScale.x) : 1f;

        /// <summary>揺れを止め、関節を初めの姿勢に戻す</summary>
        public void Reset()
        {
            RestorePose();
            foreach (var spring in _springs)
            {
                foreach (var joint in spring.joints)
                {
                    joint.currentTail = joint.tail.position;
                    joint.prevTail = joint.currentTail;
                }
            }
            CaptureRoot();
        }

        /// <summary>関節の向きを初めの姿勢に戻す（SDK のプレビューを止めるときなど）</summary>
        public void RestorePose()
        {
            foreach (var spring in _springs)
            {
                foreach (var joint in spring.joints)
                {
                    if (joint.transform != null) joint.transform.localRotation = joint.initialLocalRotation;
                }
            }
        }

        /// <summary>
        /// deltaTime 秒だけ進める。windowShift は、このあいだにキャラクターが実際には動かずにウィンドウだけ動いた量（ワールドの長さ・向き）。
        /// 揺れモノごとの windowForce を掛けて、慣性として揺れに加える
        /// </summary>
        public void Step(float deltaTime, Vector3 windowShift = default)
        {
            if (_root == null) return;

            float dt = Mathf.Min(deltaTime, MaxDeltaTime);
            float scale = RootScale;
            if (dt <= 0f || scale <= 0f) return;

            ApplyRootChange(scale);

            foreach (var spring in _springs)
            {
                var shift = windowShift * spring.windowForce;
                foreach (var joint in spring.joints)
                {
                    if (joint.transform == null) continue;

                    joint.currentTail -= shift;
                    joint.prevTail -= shift;
                    StepJoint(joint, spring.colliders, dt, scale);
                }
            }
        }

        /// <summary>ルートの回転・拡大率の変化を、先端の位置にもそのまま反映する（揺れにしない）</summary>
        void ApplyRootChange(float scale)
        {
            var delta = _root.rotation * Quaternion.Inverse(_lastRootRotation);
            float ratio = _lastRootScale > 0f ? scale / _lastRootScale : 1f;
            bool rotated = Quaternion.Angle(delta, Quaternion.identity) > 0.001f;
            bool scaled = Mathf.Abs(ratio - 1f) > 1e-6f;

            if (rotated || scaled)
            {
                foreach (var spring in _springs)
                {
                    foreach (var joint in spring.joints)
                    {
                        joint.currentTail = _lastRootPosition + delta * (joint.currentTail - _lastRootPosition) * ratio;
                        joint.prevTail = _lastRootPosition + delta * (joint.prevTail - _lastRootPosition) * ratio;
                    }
                }
            }

            _lastRootPosition = _root.position;
            _lastRootRotation = _root.rotation;
            _lastRootScale = scale;
        }

        static void StepJoint(Joint joint, List<Collider> colliders, float dt, float scale)
        {
            var transform = joint.transform;
            var settings = joint.settings;
            var parentRotation = transform.parent != null ? transform.parent.rotation : Quaternion.identity;
            var restRotation = parentRotation * joint.initialLocalRotation;
            var position = transform.position;

            //今の拡大率での長さ（ルートの拡大率が変わっても形を保つ）
            float length = transform.TransformVector(joint.localTail).magnitude;
            var restDirection = restRotation * joint.localTail.normalized;

            var inertia = (joint.currentTail - joint.prevTail) * (1f - Mathf.Clamp01(settings.dragForce));
            var stiffness = restDirection * (settings.stiffness * dt * scale);
            var gravity = settings.gravityDir.normalized * (settings.gravityPower * dt * scale);
            var next = joint.currentTail + inertia + stiffness + gravity;

            next = position + (next - position).normalized * length;
            next = Collide(next, position, length, colliders, settings.hitRadius * scale, scale);

            joint.prevTail = joint.currentTail;
            joint.currentTail = next;

            var direction = next - position;
            if (direction.sqrMagnitude > 1e-12f)
            {
                transform.rotation = Quaternion.FromToRotation(restDirection, direction) * restRotation;
            }
        }

        static Vector3 Collide(Vector3 tail, Vector3 position, float length, List<Collider> colliders, float hitRadius, float scale)
        {
            foreach (var collider in colliders)
            {
                if (collider.transform == null) continue;

                var head = collider.transform.TransformPoint(collider.offset);
                var center = collider.shape == CompanionSpringBoneColliderShape.Capsule
                    ? ClosestPointOnSegment(head, collider.transform.TransformPoint(collider.tail), tail)
                    : head;
                float radius = collider.radius * scale + hitRadius;

                var offset = tail - center;
                float distance = offset.magnitude;
                if (distance >= radius) continue;

                var pushed = distance > 1e-6f ? center + offset / distance * radius : center + Vector3.up * radius;
                tail = position + (pushed - position).normalized * length;
            }
            return tail;
        }

        static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 point)
        {
            var ab = b - a;
            float lengthSquared = ab.sqrMagnitude;
            if (lengthSquared < 1e-12f) return a;
            float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / lengthSquared);
            return a + ab * t;
        }
    }
}
