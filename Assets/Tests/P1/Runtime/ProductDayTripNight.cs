using DeepDive.Composition;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #326 explicit development fixture (-p326-trip-night): the normal day's boat trip (all players board at the pier
    // end, go out, come back, get off) under a night sky. The host applies a LABELLED clock fixture (22:00) when the trip
    // step starts and puts the saved minute back once everyone is ashore again (the home step). Every process records what
    // its own sky said when it got into its seat and when it got out, so a guest's night is checked, not assumed. Without
    // the flag only the boarding and disembarking moments are recorded. No teleport, no speed change.
    public sealed partial class ProductDaySmokeDriver
    {
        private bool TripNight => Arg("-p326-trip-night") == "1";
        private int tripNightSavedMinute = -1;
        private bool tripSeatedSeen;

        // Called on every frame of the trip steps (10..12) and once on the home step.
        private void NoteTripBoarding()
        {
            if (trip == null) return;
            var seated = trip.IsSeated;
            if (seated && !tripSeatedSeen)
            {
                report.tripBoardings++;
                report.tripNightAtBoard = Mathf.Max(report.tripNightAtBoard, SharedDaylight.Night());
                report.tripSeatedTogether = Mathf.Max(report.tripSeatedTogether, trip.SeatedCount.Value);
            }
            if (!seated && tripSeatedSeen)
            {
                report.tripDisembarks++;
                report.tripNightAtDisembark = Mathf.Max(report.tripNightAtDisembark, SharedDaylight.Night());
            }
            if (seated) report.tripSeatedTogether = Mathf.Max(report.tripSeatedTogether, trip.SeatedCount.Value);
            tripSeatedSeen = seated;
        }

        private void TripNightClock(bool night)
        {
            if (!Host || !TripNight) return;
            var engine = adapter.GetComponent<DayNetworkBinding>()?.Engine;
            if (engine == null) return;
            var saved = engine.ExportDay();
            if (night && tripNightSavedMinute < 0) { tripNightSavedMinute = saved.ClockMinute; saved.ClockMinute = 22 * 60; engine.RestoreDay(saved); }
            else if (!night && tripNightSavedMinute >= 0) { saved.ClockMinute = tripNightSavedMinute; tripNightSavedMinute = -1; engine.RestoreDay(saved); }
        }
    }
}
