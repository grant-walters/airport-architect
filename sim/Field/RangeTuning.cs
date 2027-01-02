namespace AirportSim;

/// <summary>Numbers for booking inside time ranges, which is a trial. All are guesses, set by measuring whole days with automatic players. Minutes unless they say otherwise.</summary>
public static class RangeTuning
{
    /// <summary>How wide a range is. Visitors differ a lot, pilots who live here less.</summary>
    public const int VisitorLeast = 60, VisitorMost = 240, LocalLeast = 30, LocalMost = 90;
    /// <summary>How long ahead visitors ask, and how long those stay who don't stay the night. Earlier than with fixed times, so there is something to slide about.</summary>
    public const int AskLeast = 90, AskMost = 420, StayLeast = 40, StayMost = 360; public const double OvernightShare = 0.15;
    /// <summary>How long those stay who sleep over. They come late in the day and leave in the morning.</summary>
    public const int NightLeast = 14 * 60, NightMost = 17 * 60;
    /// <summary>The share of visitors who ask the day before, between these times, and until when they all wait for an answer. So tomorrow can be laid out in one go.</summary>
    public const double PlannedShare = 0.5; public const int PlannedFrom = 13 * 60, PlannedTo = 18 * 60, PlannedUntil = 20 * 60;
    /// <summary>How long before that the game reminds the player.</summary>
    public const int RemindBefore = 45;
    /// <summary>On the first day of the trial those requests are there at once, and wait until then.</summary>
    public const int FirstUntil = 7 * 60 + 15, FirstLanding = 7 * 60 + 45;
    /// <summary>Visitors a day, as a share of what the airfield gets with fixed times.</summary>
    public const double Visitors = 1.35;
    /// <summary>The share of visitors with a best time, how close to it counts, and what they pay extra for it, as a share of the landing fee.</summary>
    public const double BestShare = 0.6, BestWithin = 10, BestPays = 0.5;
    /// <summary>A flight this close is fixed. Its pilot is getting ready, so it can't be moved any more.</summary>
    public const int FixedBefore = 30, LocalFixedBefore = 45;
    /// <summary>A new request can go this far outside its range. The pilot then pays this share of the landing fee, and that time is final.</summary>
    public const int OutsideMost = 60; public const double OutsidePays = 0.5;
    /// <summary>Room left between two visits on one tie-down when there is enough. Less is possible, and then somebody late makes the next one circle.</summary>
    public const int Room = 20;
    /// <summary>The share of visitors who call shortly before landing to say they are running late, how long before, and by how much. Then the plan has to be put right.</summary>
    public const double LateShare = 0.18; public const int LateCall = 40, LateLeast = 20, LateMost = 60;
    /// <summary>Visitors who are in the air nearby already: how many of those who ask on the day, how soon they want to land, how long they wait for an answer, how long they stay, and what share of the landing fee they pay on top.</summary>
    public const double DropInShare = 0.35, DropInPays = 1; public const int DropInFrom = 25, DropInTo = 75, DropInAnswer = 15, DropInStay = 30, DropInStayMost = 70;

    // The ready-made airfield for trying it: tie-downs left for visitors, money and goodwill.
    public const int TrialSpots = 3; public const float TrialMoney = 4000, TrialGoodwill = 70;
}
