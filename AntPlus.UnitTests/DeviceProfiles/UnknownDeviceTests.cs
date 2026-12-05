using Microsoft.Extensions.Logging;
using Moq;
using SmallEarthTech.AntPlus.DeviceProfiles;
using SmallEarthTech.AntRadioInterface;
using System;
using System.Linq;
using Xunit;

namespace AntPlus.UnitTests.DeviceProfiles
{
    public class UnknownDeviceTests
    {
        private readonly UnknownDevice _unknownDevice;

        public UnknownDeviceTests()
        {
            _unknownDevice = new(new ChannelId(0), Mock.Of<IAntChannel>(), Mock.Of<ILogger<UnknownDevice>>(), It.IsAny<int>());
        }

        [Fact]
        public void Parse_EmptyPageCollection_PageAdded()
        {
            // Arrange
            byte[] dataPage = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88];

            // Act
            _unknownDevice.Parse(dataPage);

            // Assert
            Assert.Single(_unknownDevice.DataPages);
            Assert.True(_unknownDevice.DataPages[0].SequenceEqual(dataPage));
        }

        [Fact]
        public void Parse_Update_PageUpdated()
        {
            // Arrange
            byte[] dataPage = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88];
            byte[] updatePage = [0x11, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x88];

            // Act
            _unknownDevice.Parse(dataPage);
            _unknownDevice.Parse(updatePage);

            // Assert
            Assert.Single(_unknownDevice.DataPages);
            Assert.True(_unknownDevice.DataPages[0].SequenceEqual(updatePage));
        }
        [Fact]
        public void Parse_UpdatedPage_ReplacesOnlyMatchingPage()
        {
            byte[] first = [0x11, 1, 2, 3, 4, 5, 6, 7];
            byte[] second = [0x12, 8, 9, 10, 11, 12, 13, 14];
            byte[] update = [0x11, 15, 16, 17, 18, 19, 20, 21];

            _unknownDevice.Parse(first);
            _unknownDevice.Parse(second);
            _unknownDevice.Parse(update);

            Assert.Equal(2, _unknownDevice.DataPages.Count);
            Assert.Same(update, _unknownDevice.DataPages[0]);
            Assert.Same(second, _unknownDevice.DataPages[1]);
            Assert.Equal((byte)15, _unknownDevice.DataPages[0][1]);
            Assert.Equal((byte)8, _unknownDevice.DataPages[1][1]);
        }
    }
}
