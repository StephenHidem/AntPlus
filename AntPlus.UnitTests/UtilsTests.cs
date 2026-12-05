using System;
using AntPlusUtils = SmallEarthTech.AntPlus.Utils;
using Xunit;

namespace AntPlus.UnitTests;

public class UtilsTests
{
    [Fact]
    public void CalculateDelta_ByteRollover_ReturnsWrappedDeltaAndUpdatesPreviousValue()
    {
        byte previous = 250;

        int delta = AntPlusUtils.CalculateDelta(5, ref previous);

        Assert.Equal(11, delta);
        Assert.Equal((byte)5, previous);
    }

    [Fact]
    public void CalculateDelta_UShortRollover_ReturnsWrappedDeltaAndUpdatesPreviousValue()
    {
        ushort previous = 65530;

        int delta = AntPlusUtils.CalculateDelta(4, ref previous);

        Assert.Equal(10, delta);
        Assert.Equal((ushort)4, previous);
    }

    [Fact]
    public void ComputeAverageAngularVelocity_UsesAntTicksPerSecond()
    {
        double velocity = AntPlusUtils.ComputeAvgAngularVelocity(3, 6144);

        Assert.Equal(2 * Math.PI, velocity, 10);
    }

    [Fact]
    public void ComputeAverageTorque_UsesEventCountAndAntScale()
    {
        double torque = AntPlusUtils.ComputeAvgTorque(64, 4);

        Assert.Equal(0.5, torque, 10);
    }

    [Fact]
    public void ComputeAverageSpeedAndDistance_UseWheelCircumferenceAndTickDeltas()
    {
        Assert.Equal(7.56, AntPlusUtils.ComputeAvgSpeed(2.1, 1, 2048), 10);
        Assert.Equal(6.3, AntPlusUtils.ComputeDeltaDistance(2.1, 3), 10);
    }

    [Fact]
    public void RotateLeftAndRight_RotateBitsAcrossWordBoundary()
    {
        Assert.Equal((ushort)0x2341, AntPlusUtils.RotateLeft(0x1234, 4));
        Assert.Equal((ushort)0x4123, AntPlusUtils.RotateRight(0x1234, 4));
    }

    [Fact]
    public void DegreeAndSemicircleConversions_PreserveNegativeAndQuarterTurnValues()
    {
        Assert.Equal(1073741824, AntPlusUtils.DegreesToSemicircles(90));
        Assert.Equal(90, AntPlusUtils.SemicirclesToDegrees(1073741824), 10);
        Assert.Equal(-90, AntPlusUtils.SemicirclesToDegrees(-1073741824), 10);
    }
}