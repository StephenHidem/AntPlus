using AntFileShare;
using Xunit;

namespace AntPlus.UnitTests;

public class AntFSTests
{
    [Fact]
    public void ParseClientBeacon_LinkState_DecodesFlagsAndDeviceDescriptor()
    {
        var parser = new AntFS();
        byte[] beacon = [0x00, 0x3B, (byte)ClientDeviceState.Link, (byte)AuthenticationType.PairingOnly, 0x78, 0x56, 0x34, 0x12];

        parser.ParseClientBeacon(beacon);

        Assert.Equal(BeaconChannelPeriod._4Hz, parser.ChannelPeriod);
        Assert.True(parser.DataAvailable);
        Assert.True(parser.UploadEnabled);
        Assert.True(parser.PairingEnabled);
        Assert.Equal(ClientDeviceState.Link, parser.DeviceState);
        Assert.Equal(AuthenticationType.PairingOnly, parser.Authentication);
        Assert.Equal(0x12345678u, parser.DeviceDescriptor);
        Assert.Equal(0u, parser.HostSerialNumber);
    }

    [Fact]
    public void ParseClientBeacon_TransportState_DecodesHostSerialNumber()
    {
        var parser = new AntFS();
        byte[] beacon = [0, 0x07, (byte)ClientDeviceState.Transport, (byte)AuthenticationType.PassThru, 0xEF, 0xCD, 0xAB, 0x89];

        parser.ParseClientBeacon(beacon);

        Assert.Equal(ClientDeviceState.Transport, parser.DeviceState);
        Assert.Equal(0x89ABCDEFu, parser.HostSerialNumber);
        Assert.Equal(0u, parser.DeviceDescriptor);
        Assert.False(parser.UploadEnabled);
    }

    [Fact]
    public void ParseCommandResponse_Authenticate_DecodesStatusSerialAndAuthenticationString()
    {
        var parser = new AntFS();
        byte[] response = [0, (byte)CommandResponse.Authenticate, (byte)AuthenticationResponse.Accept, 3,
            0x44, 0x33, 0x22, 0x11, 0xA1, 0xB2, 0xC3];

        parser.ParseCommandResponse(response);

        Assert.Equal(AuthenticationResponse.Accept, parser.AuthenticationResponse);
        Assert.Equal(0x11223344u, parser.ClientSerialNumber);
        Assert.Equal(new byte[] { 0xA1, 0xB2, 0xC3 }, parser.AuthenicationString);
    }

    [Fact]
    public void ParseCommandResponse_DownloadRequest_DecodesMetadataAndData()
    {
        var parser = new AntFS();
        byte[] response = new byte[20];
        response[1] = (byte)CommandResponse.DownloadRequest;
        response[2] = (byte)DownloadRequestResponse.BadCrc;
        response[4] = 0xF4; response[5] = 0xFF; response[6] = 0xFF; response[7] = 0xFF;
        response[8] = 0x40; response[9] = 0x30; response[10] = 0x20; response[11] = 0x10;
        response[12] = 0x04; response[13] = 0x03; response[14] = 0x02; response[15] = 0x01;
        response[16] = 0xA1; response[17] = 0xB2; response[18] = 0xC3; response[19] = 0xD4;

        parser.ParseCommandResponse(response);

        Assert.Equal(DownloadRequestResponse.BadCrc, parser.DownloadResponse);
        Assert.Equal(-12, parser.TotalRemaingDataLength);
        Assert.Equal(0x10203040u, parser.DataOffset);
        Assert.Equal(0x01020304u, parser.FileSize);
        Assert.Equal(new byte[] { 0xA1, 0xB2, 0xC3, 0xD4 }, parser.DownloadData);
    }

    [Fact]
    public void ParseCommandResponse_UploadRequest_DecodesLimitsAndLastOffset()
    {
        var parser = new AntFS();
        byte[] response = new byte[24];
        response[1] = (byte)CommandResponse.UploadRequest;
        response[2] = (byte)UploadRequestResponse.NotEnoughSpace;
        response[4] = 0x04; response[5] = 0x03; response[6] = 0x02; response[7] = 0x01;
        response[8] = 0x08; response[9] = 0x07; response[10] = 0x06; response[11] = 0x05;
        response[12] = 0x0C; response[13] = 0x0B; response[14] = 0x0A; response[15] = 0x09;

        parser.ParseCommandResponse(response);

        Assert.Equal(UploadRequestResponse.NotEnoughSpace, parser.UploadResponse);
        Assert.Equal(0x01020304u, parser.LastDataOffset);
        Assert.Equal(0x05060708u, parser.MaxFileSize);
        Assert.Equal(0x090A0B0Cu, parser.MaxBlockSize);
    }

    [Fact]
    public void ParseCommandResponse_EraseAndUploadData_DecodesIndependentStatusValues()
    {
        var parser = new AntFS();
        parser.ParseCommandResponse([0, (byte)CommandResponse.EraseRequest, (byte)EraseResponse.NotReady]);
        parser.ParseCommandResponse([0, (byte)CommandResponse.UploadData, (byte)UploadDataResponse.Failed]);

        Assert.Equal(EraseResponse.NotReady, parser.EraseResponse);
        Assert.Equal(UploadDataResponse.Failed, parser.UploadDataResponse);
    }
}