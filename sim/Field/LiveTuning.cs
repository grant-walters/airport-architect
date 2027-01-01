namespace AirportSim;

/// <summary>Numbers for directing planes live, which is a trial. All are guesses unless they say otherwise. Seconds are seconds of play at 1×, five to a game minute.</summary>
public static class LiveTuning
{
    // The circuit, in metres from the runway. Real ones are about three times as long, which would take too long to watch.
    public const float Wide = 260, Beyond = 150, TurnIn = 480, FlyOn = 900, JoinFrom = 500, Commit = 350;
    public const float CircuitHeight = 45, TurnRate = 0.5f, Climb = 3, KeepBehind = 140;

    /// <summary>Seconds to spare that pilots want before they go by themselves. A player can cut it finer.</summary>
    public const float Margin = 14;
    /// <summary>Seconds before it would turn in at which a plane in the air asks.</summary>
    public const float AskAhead = 45;
    /// <summary>Seconds ahead for which a plane on the ground minds blocking the way off the runway.</summary>
    public const float ExitAhead = 60;
    /// <summary>Game minutes after which a plane on the ground that gets no answer takes the next gap, and after which it just goes.</summary>
    public const double NextGap = 7, JustGo = 20;
    /// <summary>Game minutes before dark from which pilots on the ground don't wait for an answer, so that nobody is left at the runway for the night.</summary>
    public const double HurryBeforeDusk = 40;
    /// <summary>Game minutes before dark after which nobody sets off for the runway.</summary>
    public const double LastTaxi = 12;
    /// <summary>Game minutes after dark in which whoever is in line at the runway still goes.</summary>
    public const double LastLight = 40;
    /// <summary>Game minutes after which a plane on the ground stops waiting for the player.</summary>
    public const double WaitLasts = 30;
    /// <summary>Game minutes without anything to sort out before fast forward comes back.</summary>
    public const double CalmFor = 5;

    // Waiting, in game minutes. The first lap costs nothing.
    public const double Prompt = 4, Lap = 17; public const float PerMinute = -0.06f, WorstWait = -1.2f, LowFuelWait = -2f; public const double LowFuelFor = 9;
    public const float TurnedAway = -0.6f;

    // Students. Real fees for a touch-and-go are mostly between nothing and $25, or a quarter to half of a landing.
    public const float StudentFee = 10, StudentGoodwill = 0.1f, StudentGoodwillDay = 2; public const int MostStudents = 3;
    /// <summary>How much a student minds waiting, compared with others, and the most one landing can cost.</summary>
    public const float StudentMinds = 0.3f, StudentWorst = -0.4f;
    public static readonly (int from, int to) Laps = (4, 6), BetweenLessons = (6, 20);
    public const double LowFuelShare = 0.12, FirstSoloShare = 0.25;

    // Waves, in minutes since midnight. Real small airfields have about a quarter of their day's traffic in the two busiest hours; these are a little sharper.
    public static readonly (int from, int to)[] Waves = [(8 * 60, 11 * 60), (14 * 60 + 30, 17 * 60 + 30)];
    /// <summary>Flights in a wave come in small groups this many minutes apart, and share of the day's flights that start in each wave.</summary>
    public const int GroupEvery = 35, GroupWide = 7; public const double WaveShare = 0.4;
    /// <summary>Visitors compared with the usual game. There, people also turn up when nothing has happened for a while, which would spoil the waves.</summary>
    public const float VisitorShare = 1.2f;
}
