using Microsoft.Extensions.Logging;
using Moq;
using SmallEarthTech.AntPlus.DeviceProfiles.BikeSpeedAndCadence;
using SmallEarthTech.AntRadioInterface;
using Xunit;

namespace AntPlus.UnitTests.DeviceProfiles.BikeSpeedAndCadence
{
    public class CombinedSpeedAndCadenceSensorTests
    {
        private readonly CombinedSpeedAndCadenceSensor _sensor;

        public CombinedSpeedAndCadenceSensorTests()
        {
            _sensor = new CombinedSpeedAndCadenceSensor(new ChannelId(0), Mock.Of<IAntChannel>(), Mock.Of<ILogger<CombinedSpeedAndCadenceSensor>>(), It.IsAny<int>());
            byte[] dataPage = new byte[8];
            _sensor.Parse(dataPage);
        }

        [Fact]
        public void Parse_SpeedCadenceDistance_ExpectedSpeedCadenceDistance()
        {
            // Arrange
            byte[] dataPage = [0x00, 0x04, 0x02, 0x00, 0x00, 0x04, 0x05, 0x00];

            // Act
            _sensor.Parse(
                dataPage);

            // Assert
            Assert.Equal(120, _sensor.InstantaneousCadence);
            Assert.Equal(11, _sensor.InstantaneousSpeed);
            Assert.Equal(11, _sensor.AccumulatedDistance);
        }
        [Fact]
        public void Parse_EventCountersRollover_AccumulatesSpeedCadenceAndDistance()
        {
            var sensor = new CombinedSpeedAndCadenceSensor(new ChannelId(0), Mock.Of<IAntChannel>(),
                Mock.Of<ILogger<CombinedSpeedAndCadenceSensor>>(), 2000);
            sensor.Parse([0xE8, 0xFD, 0xFF, 0xFF, 0xE8, 0xFD, 0xFF, 0xFF]);
            sensor.Parse([0xD0, 0x01, 0x00, 0x00, 0xD0, 0x01, 0x00, 0x00]);

            Assert.Equal(61.44, sensor.InstantaneousCadence, 0.0001);
            Assert.Equal(2.2528, sensor.InstantaneousSpeed, 0.0001);
            Assert.Equal(2.2, sensor.AccumulatedDistance, 0.0001);
        }
    }
}
