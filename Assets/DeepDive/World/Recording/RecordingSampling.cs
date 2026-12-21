using System.Collections.Generic;
using DeepDive.Core.Contracts;
using UnityEngine;

namespace DeepDive.World
{
    // The host's per-tick judging of every open take on one subject, shared by the networked
    // RecordingSubject (fish, events) and the local BossRecordingSubject (#403). One copy of the rule:
    // the boss is filmed by exactly the framing, occlusion and light checks a fish is.
    public static class RecordingSampling
    {
        private const float OwnCapsuleReach = 0.1f;

        public static void Tick(RecordingSession session, List<ulong> recorders, RecordingTuning tuning,
            Vector3 subject, float subjectRadius, float light01, LayerMask occluders, Transform self,
            RaycastHit[] buffer, float deltaTime)
        {
            for (var i = recorders.Count - 1; i >= 0; i--)
            {
                var player = new PlayerId(recorders[i]);
                if (!session.IsRecording(player))
                {
                    recorders.RemoveAt(i);
                    continue;
                }

                // A diver whose camera went away banks no time but does not fail retroactively -
                // the take stays open and resumes if the camera comes back (IRecorderView).
                if (!RecorderViews.TryGetActive(player, out var view)) continue;

                var eye = view.EyePosition;
                var framing = tuning;
                if (view is IRecordingStabilityView stability && stability.ExtraOffAxisToleranceDegrees > 0f)
                {
                    framing = new RecordingTuning(tuning.MinDistanceMetres, tuning.MaxDistanceMetres,
                        Mathf.Min(89f, tuning.MaxOffAxisDegrees + stability.ExtraOffAxisToleranceDegrees),
                        tuning.MinFrameFill, tuning.IdealFrameFill, tuning.CenteringWeight);
                }
                var sample = RecordingCameraRules.Sample(eye, view.EyeForward, view.VerticalFieldOfViewDegrees,
                    subject, subjectRadius, IsOccluded(eye, subject, occluders, self, buffer), framing,
                    session.TierFor(player), light01);
                session.Tick(player, deltaTime, sample);
            }
        }

        // Solid geometry between the camera and the subject makes the shot worthless. Hits on
        // the subject's own hierarchy are skipped: its collider sits between the eye and its
        // centre by definition, so counting it would refuse every shot. Anything else in the
        // mask blocks. A buffer this size cannot realistically fill with self-hits alone, and a
        // full buffer already contains a blocker, so overflow needs no separate case.
        public static bool IsOccluded(Vector3 eye, Vector3 subject, LayerMask occluders, Transform self,
            RaycastHit[] buffer)
        {
            var toSubject = subject - eye;
            var distance = toSubject.magnitude;
            if (distance <= 0.0001f) return false;

            var hits = Physics.RaycastNonAlloc(eye, toSubject / distance, buffer, distance,
                occluders, QueryTriggerInteraction.Ignore);

            for (var i = 0; i < hits; i++)
            {
                var hit = buffer[i].collider;
                if (hit == null) continue;
                if (self != null && hit.transform.IsChildOf(self)) continue;
                // Just under the water line the eye sits right above the diver's own capsule (#219). This check
                // is given the eye, not the diver, but no other diver's capsule can be this close to it.
                if (hit is CharacterController && buffer[i].distance <= OwnCapsuleReach) continue;
                return true;
            }
            return false;
        }
    }
}
