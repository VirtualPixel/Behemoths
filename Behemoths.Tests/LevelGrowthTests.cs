using Behemoths.Services;
using Xunit;

namespace Behemoths.Tests
{
    public class LevelGrowthTests
    {
        [Fact]
        public void FirstBossLevelGetsTheConfiguredNumbers()
        {
            Assert.Equal(1f, LevelGrowth.At(0, 8f));
            Assert.Equal(1f, LevelGrowth.At(-2, 8f));
            Assert.Equal(75f, LevelGrowth.HitCap(75f, 1f));
        }

        [Fact]
        public void EveryLevelIsWorseThanTheLast()
        {
            for (int past = 1; past <= 1000; past++)
            {
                Assert.True(LevelGrowth.At(past, 8f) > LevelGrowth.At(past - 1, 8f));
                Assert.True(LevelGrowth.Flattening(past, 8f) > LevelGrowth.Flattening(past - 1, 8f));
            }
        }

        [Fact]
        public void Level200IsStillAFightNotASlog()
        {
            int health = LevelGrowth.Health(250, 3f * LevelGrowth.Flattening(197, 8f));
            Assert.InRange(health, 2_400, 2_750);
        }

        [Theory]
        [InlineData(100)]
        [InlineData(240)]
        [InlineData(4100)]
        public void AFullHealthBarSurvivesAHitItWouldHaveSurvived(int maxHealth)
        {
            for (int past = 0; past <= 2000; past += 50)
            {
                float growth = LevelGrowth.Flattening(past, 4f);
                int hit = LevelGrowth.Hit(50, 2f * growth, maxHealth, LevelGrowth.HitCap(75f, growth));
                Assert.InRange(hit, 50, maxHealth - 1);
            }
        }

        [Fact]
        public void ACapOf100IsNoCap()
        {
            Assert.Equal(100f, LevelGrowth.HitCap(100f, 5f));
            Assert.Equal(500, LevelGrowth.Hit(50, 10f, 100, 100f));
        }

        [Fact]
        public void AHitThatAlreadyKilledStillDoes() =>
            Assert.Equal(200, LevelGrowth.Hit(200, 2f, 100, 75f));

        [Fact]
        public void NothingWrapsAround()
        {
            Assert.Equal(1_000_000_000, LevelGrowth.Health(500, 1e9f));
            Assert.Equal(1_000_000_000, LevelGrowth.Hit(500, 1e9f, 100, 100f));
            Assert.Equal(10_000_000f, LevelGrowth.Value(50_000f, 1e9f));
        }

        [Fact]
        public void ValueNeverGoesDown() =>
            Assert.Equal(20_000_000f, LevelGrowth.Value(20_000_000f, 2f));
    }
}
