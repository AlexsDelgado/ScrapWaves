using NUnit.Framework;
using UnityEngine;

public sealed class VictoryProgressionTests
{
    [TestCase(0, 1f, 1f, 1f)]
    [TestCase(1, 1.1f, 1.1f, 1f)]
    [TestCase(3, 1.3f, 1.1f, 1.1f)]
    [TestCase(6, 1.6f, 1.2f, 1.2f)]
    [TestCase(9, 1.9f, 1.3f, 1.3f)]
    [TestCase(14, 1.9f, 1.3f, 1.3f)]
    public void EscapeBonusesStackAdditively(int wins, float hp, float damage, float speed)
    {
        var tier = new VictoryTier(wins);
        Assert.That(tier.Hp, Is.EqualTo(hp).Within(.0001f));
        Assert.That(tier.Damage, Is.EqualTo(damage).Within(.0001f));
        Assert.That(tier.Speed, Is.EqualTo(speed).Within(.0001f));
    }

    [Test]
    public void MetaModifiersOperateOnFinalRunValues()
    {
        Assert.That(VictoryTier.ApplyFinal(10 * 3, new VictoryTier(3).Hp), Is.EqualTo(39f).Within(.0001f));
        Assert.That(VictoryTier.ApplyFinal(15f, 1.15f), Is.EqualTo(17.25f).Within(.0001f));
    }

    [TestCase(1, "10% extra health on all enemies.\n10% extra damage on all enemies")]
    [TestCase(2, "10% extra health on all enemies\n10% extra speed on all enemies")]
    [TestCase(3, "10% extra health on all enemies\nTinkering Benches now have a growing chance to break after each use\nThe Stalker just got harder!")]
    [TestCase(4, "10% extra health on all enemies\n10% extra damage on all enemies")]
    [TestCase(5, "10% extra health on all enemies\n10% extra speed on all enemies")]
    [TestCase(6, "10% extra health on all enemies\nThe Destroyer just got harder!")]
    [TestCase(7, "10% extra health on all enemies\n10% extra damage on all enemies")]
    [TestCase(8, "10% extra health on all enemies\n10% extra speed on all enemies")]
    [TestCase(9, "10% extra health on all enemies\nEndless Mode unlocked!\nSomething rumbles underneath the Scrapyard…")]
    public void AdvancementTooltipsMatchTheDesignTable(int tier, string expected)
    {
        Assert.That(VictoryTier.Describe(tier), Is.EqualTo(expected));
    }


    [Test]
    public void BenchBossAndEndlessGatesUnlockAtTheirOwnTiers()
    {
        Assert.That(new VictoryTier(2).CanRotateBenches, Is.False);
        Assert.That(new VictoryTier(3).CanRotateBenches, Is.True);
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(2), true, .1f), Is.EqualTo(1f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(3), true, .51f), Is.EqualTo(1f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(3), true, .5f), Is.EqualTo(1.1f).Within(.0001f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(3), true, .25f), Is.EqualTo(1.3f).Within(.0001f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(5), false, .25f), Is.EqualTo(1f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(6), false, .25f), Is.EqualTo(1.3f).Within(.0001f));
        Assert.That(new VictoryTier(8).Endless, Is.False);
        Assert.That(new VictoryTier(9).Endless, Is.True);
    }
}
