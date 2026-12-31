using Xunit;

namespace AirportSim.Tests;

public class MusicTests
{
    static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "game", "music");

    [Fact]
    public void EveryTitleHasItsOwnTrack()
    {
        var tracks = AirportTitle.All.Select(t => File.ReadAllBytes(Path.Combine(Folder(), t.Id + ".ogg"))).ToList();
        Assert.Equal(tracks.Count, tracks.Select(Convert.ToHexString).Distinct().Count());
    }

    [Theory]
    [InlineData("Tylero", "field", 1, "field"), InlineData("Tylero", "executive", 1, "executive"), InlineData("Tylero Regional Airport", "", 1, "regional")]
    [InlineData("Tylero Intl.", "", 1, "international"), InlineData("Field of Dreams", "", 1, "municipal"), InlineData("Tylero", "unknown", 2, "regional"), InlineData("", "", 2, "regional")]
    public void TheTitlePicksTheMusic(string name, string title, int stage, string tune) => Assert.Equal(tune, AirportTitle.Tune(name, title, stage));
}
