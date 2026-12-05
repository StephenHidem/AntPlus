#nullable enable

using Microsoft.Extensions.Logging;
using SmallEarthTech.AntPlus.Extensions.Logging;
using SmallEarthTech.AntRadioInterface;
using Xunit;

namespace AntPlus.UnitTests;

public class LoggerExtensionsTests
{
    [Fact]
    public void LogUnknownDataPage_RecordsWarningWithPageBytesAndDeviceNumber()
    {
        var logger = new RecordingLogger();

        logger.LogUnknownDataPage([0xA5, 0x01, 0xFF], 4660);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(1000, entry.EventId.Id);
        Assert.Equal("DeviceNumber=4660: Unknown data page# 0xA5, Data page = A5-01-FF", entry.Message);
    }

    [Fact]
    public void LogSendAcknowledgedMessage_WithResult_RecordsChannelAndResult()
    {
        var logger = new RecordingLogger();

        logger.LogSendAcknowledgedMessage(3, 0x1234ABCD, [0x4E, 0, 1], MessagingReturnCode.Pass, "SetPage");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Debug, entry.Level);
        Assert.Equal(1003, entry.EventId.Id);
        Assert.Equal("SetPage: Channel index = 3, Channel ID = 0x1234ABCD, Page# 0x4E, Result = Pass", entry.Message);
    }

    [Fact]
    public void LogUnhandledAntResponse_NullPayload_RecordsResponseIdentityAndNullMarker()
    {
        var logger = new RecordingLogger();
        var response = new TestAntResponse
        {
            ChannelNumber = 7,
            ResponseId = MessageId.BroadcastData,
            Payload = null
        };

        logger.LogUnhandledAntResponse(response, "Dispatch");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(1011, entry.EventId.Id);
        Assert.Equal("Dispatch: Unhandled ANT response. Channel# 7, Response ID = BroadcastData, Payload = Null", entry.Message);
    }

    private sealed class TestAntResponse : AntResponse
    {
        public new byte ChannelNumber { set => base.ChannelNumber = value; }
        public new MessageId ResponseId { set => base.ResponseId = value; }
        public new byte[]? Payload { set => base.Payload = value; }
    }

    private sealed class RecordingLogger : ILogger
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Add(new LogEntry(logLevel, eventId, formatter(state, exception)));
        }

        public sealed record LogEntry(LogLevel Level, EventId EventId, string Message);

        private sealed class NullScope : IDisposable
        {
            public static NullScope Instance { get; } = new();
            public void Dispose() { }
        }
    }
}