using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SmallEarthTech.AntPlus;
using SmallEarthTech.AntPlus.DeviceProfiles;
using SmallEarthTech.AntPlus.DeviceProfiles.BicyclePower;
using SmallEarthTech.AntPlus.Extensions.Hosting;
using SmallEarthTech.AntRadioInterface;
using System.Reflection;
using Xunit;

namespace Hosting.UnitTests;

[Collection("Shared host service collection")]
public sealed class CoreHostingTests
{
    [Fact]
    public async Task AntCollection_BroadcastDataAddsDeviceParsesMessageAndReusesChannelEntry()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddAntPlusServices();
        using var provider = services.BuildServiceProvider();
        var radio = new Mock<IAntRadio>();
        var scanChannel = new Mock<IAntChannel>();
        var sendChannel = new Mock<IAntChannel>();
        radio.Setup(item => item.InitializeContinuousScanMode()).ReturnsAsync([scanChannel.Object, sendChannel.Object]);
        using var collection = new AntCollection(provider, radio.Object, NullLogger<AntCollection>.Instance,
            Options.Create(new TimeoutOptions { Timeout = -1, MissedMessages = null }));
        await collection.StartScanning();
        var channelId = new ChannelId((uint)(HeartRate.DeviceClass << 16) | 0x1234);
        byte[] firstPage = [0, 0, 0, 0, 0, 0, 1, 143];
        scanChannel.Raise(channel => channel.ChannelResponse += null, scanChannel.Object,
            new TestResponse(MessageId.BroadcastData, channelId, firstPage));

        var device = Assert.IsType<HeartRate>(Assert.Single(collection));
        Assert.Equal(channelId.Id, device.ChannelId.Id);
        Assert.Equal((byte)143, device.HeartRateData.ComputedHeartRate);

        byte[] nextPage = [0, 0, 0, 0, 0, 0, 2, 151];
        scanChannel.Raise(channel => channel.ChannelResponse += null, scanChannel.Object,
            new TestResponse(MessageId.BroadcastData, channelId, nextPage));
        Assert.Same(device, Assert.Single(collection));
        Assert.Equal((byte)151, device.HeartRateData.ComputedHeartRate);
    }

    [Fact]
    public void AddAntPlusServices_ReturnsCollectionAndRegistersKeyedDeviceSelectorAndSingletonCollection()
    {
        var services = new ServiceCollection();

        var returned = services.AddAntPlusServices();

        Assert.Same(services, returned);
        var heartRate = Assert.Single(services, descriptor => descriptor.IsKeyedService
            && descriptor.ServiceType == typeof(AntDevice)
            && Equals(descriptor.ServiceKey, HeartRate.DeviceClass));
        Assert.Equal(typeof(HeartRate), heartRate.KeyedImplementationType);
        var selector = Assert.Single(services, descriptor => descriptor.IsKeyedService
            && descriptor.ServiceType == typeof(ISelectImplementation)
            && Equals(descriptor.ServiceKey, BicyclePower.DeviceClass));
        Assert.Equal(ServiceLifetime.Singleton, selector.Lifetime);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(AntCollection)
            && descriptor.Lifetime == ServiceLifetime.Singleton);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IConfigureOptions<TimeoutOptions>));
    }

    [Fact]
    public void UseAntPlus_HostBuilder_RegistersServicesWhenHostIsBuilt()
    {
        IServiceCollection? configuredServices = null;
        HostBuilder builder = new();
        var returned = builder.UseAntPlus().ConfigureServices((_, services) => configuredServices = services);

        using var host = builder.Build();

        Assert.Same(builder, returned);
        Assert.NotNull(configuredServices);
        Assert.Contains(configuredServices!, descriptor => descriptor.ServiceType == typeof(AntCollection)
            && descriptor.Lifetime == ServiceLifetime.Singleton);
        Assert.Contains(configuredServices!, descriptor => descriptor.IsKeyedService
            && descriptor.ServiceType == typeof(AntDevice)
            && Equals(descriptor.ServiceKey, HeartRate.DeviceClass)
            && descriptor.KeyedImplementationType == typeof(HeartRate));
    }

    [Fact]
    public async Task HostingSendMessageChannel_TimeoutThenPass_ResetsChannelOnlyForTimeoutAndForwardsArguments()
    {
        var channelId = new ChannelId(0x00123456);
        byte[] data = [0x49, 1, 2, 3, 4, 5, 6, 7];
        const uint ackWaitTime = 731;
        var channel = new Mock<IAntChannel>();
        channel.SetupSequence(item => item.SendExtAcknowledgedDataAsync(channelId, data, ackWaitTime))
            .ReturnsAsync(MessagingReturnCode.Timeout)
            .ReturnsAsync(MessagingReturnCode.Pass);
        channel.Setup(item => item.UnassignChannel(ackWaitTime)).Returns(true);
        channel.Setup(item => item.AssignChannel(ChannelType.BaseSlaveReceive, 0, ackWaitTime)).Returns(true);
        Type implementation = typeof(AntCollection).GetNestedType("SendMessageChannel", BindingFlags.NonPublic)!;
        object coordinator = Activator.CreateInstance(implementation, new[] { channel.Object },
            Mock.Of<Microsoft.Extensions.Logging.ILogger<AntCollection>>())!;
        var send = implementation.GetMethod("SendExtAcknowledgedDataAsync");
        Assert.NotNull(send);

        var first = await (Task<MessagingReturnCode>)send.Invoke(coordinator, [channelId, data, ackWaitTime])!;
        var second = await (Task<MessagingReturnCode>)send.Invoke(coordinator, [channelId, data, ackWaitTime])!;

        Assert.Equal(MessagingReturnCode.Timeout, first);
        Assert.Equal(MessagingReturnCode.Pass, second);
        channel.Verify(item => item.SendExtAcknowledgedDataAsync(channelId, data, ackWaitTime), Times.Exactly(2));
        channel.Verify(item => item.UnassignChannel(ackWaitTime), Times.Once);
        channel.Verify(item => item.AssignChannel(ChannelType.BaseSlaveReceive, 0, ackWaitTime), Times.Once);
    }

    private sealed class TestResponse : AntResponse
    {
        public TestResponse(MessageId id, ChannelId channelId, byte[] payload)
        {
            ResponseId = id;
            ChannelId = channelId;
            Payload = payload;
        }
    }
}