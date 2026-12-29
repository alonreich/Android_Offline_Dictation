using OfflineDictation.Core;

namespace OfflineDictation.Tests;

public class ClickVolumeTests
{
    [Fact]
    public void StartsAtHalf() => Assert.Equal((0.5f, "50%"), (ClickVolume.Gain(ClickVolume.Default), ClickVolume.Label(ClickVolume.Default)));

    [Theory]
    [InlineData(-5, 0f, "Off")]
    [InlineData(0, 0f, "Off")]
    [InlineData(100, 1f, "100%")]
    [InlineData(500, 1f, "100%")]
    public void StaysInRange(int percent, float gain, string label) => Assert.Equal((gain, label), (ClickVolume.Gain(percent), ClickVolume.Label(percent)));
}
