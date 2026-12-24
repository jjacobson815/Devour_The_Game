using Accretion.Core.Rpg;
using Accretion.Core.Save;
using Accretion.Core.Sim;
using Xunit;

namespace Accretion.Tests.World;

[Collection("Whole runs")]
public sealed class CampaignSavedAreaTests
{
    [Theory]
    [InlineData(SaveMode.DebugJson)]
    [InlineData(SaveMode.ReleaseEnvelope)]
    public void ReadSavedArea_ReportsValidDiskState_WithoutChangingFiles(SaveMode mode)
    {
        string dir = Path.Combine(Path.GetTempPath(), "accretion-saved-area-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var host = new SimHost(7919, ruleset: ArenaRuleset.CampaignStadium);
        host.AddSingularity(Archetype.KerrVortex, false);
        try
        {
            string path = Path.Combine(dir, CampaignCheckpointStore.FileName);
            Assert.Equal(0, CampaignCheckpointStore.ReadSavedArea(path));
            Assert.True(CampaignCheckpointStore.TryWrite(path, host, out _, mode));
            var area1 = File.ReadAllBytes(path);
            Assert.Equal(1, CampaignCheckpointStore.ReadSavedArea(path));
            Assert.Equal(area1, File.ReadAllBytes(path));

            var player = host.Singularities[0];
            var pilot = new CampaignPilot(host.WorldSeed);
            while (player.TierIndex == 1 && host.Outcome == MatchOutcome.Ongoing && host.Tick < 30_000)
            {
                var (arena, idx) = host.SlotOf(0);
                host.SubmitInput(pilot.Think(arena, idx, player, host.Tick));
                host.Step();
            }
            Assert.Equal(2, player.TierIndex);
            Assert.True(CampaignCheckpointStore.TryWrite(path, host, out _, mode));
            var area2 = File.ReadAllBytes(path);
            Assert.Equal(2, CampaignCheckpointStore.ReadSavedArea(path));
            Assert.Equal(area2, File.ReadAllBytes(path));
            Assert.Equal(area1, File.ReadAllBytes(path + ".bak"));

            // Missing primary can recover a valid Area 2 backup. A malformed primary
            // must not silently substitute the backup; neither file may be rewritten.
            File.Copy(path, path + ".bak", overwrite: true);
            File.Delete(path);
            Assert.Equal(2, CampaignCheckpointStore.ReadSavedArea(path));
            Assert.False(File.Exists(path));
            Assert.Equal(area2, File.ReadAllBytes(path + ".bak"));
            byte[] invalid = { 0, 1, 2, 3 };
            File.WriteAllBytes(path, invalid);
            Assert.Equal(0, CampaignCheckpointStore.ReadSavedArea(path));
            Assert.Equal(invalid, File.ReadAllBytes(path));
            Assert.Equal(area2, File.ReadAllBytes(path + ".bak"));
        }
        finally
        {
            foreach (var arena in host.Arenas) arena?.World.Dispose();
            Directory.Delete(dir, true);
        }
    }
}
