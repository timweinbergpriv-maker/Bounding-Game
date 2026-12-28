namespace Bounding.Net.Tests;

public class WireTests
{
    [Fact]
    public void Numbers_and_texts_survive_the_trip()
    {
        var writer = new ByteWriter();
        uint[] unsigned = [0, 1, 127, 128, 16383, 16384, 1u << 28, uint.MaxValue];
        int[] signed = [0, 1, -1, 63, -64, 64, -65, int.MaxValue, int.MinValue];
        foreach (var value in unsigned) writer.UInt(value);
        foreach (var value in signed) writer.Int(value);
        writer.Fixed16(54321);
        writer.Flag(true);
        writer.Text("Geht in Deckung – größer");

        var reader = new ByteReader(writer.Written);
        foreach (var value in unsigned) Assert.Equal(value, reader.UInt());
        foreach (var value in signed) Assert.Equal(value, reader.Int());
        Assert.Equal(54321, reader.Fixed16());
        Assert.True(reader.Flag());
        Assert.Equal("Geht in Deckung – größer", reader.Text(100));
        reader.End();
    }

    [Fact]
    public void Small_numbers_take_one_byte()
    {
        var writer = new ByteWriter();
        writer.UInt(127u);
        writer.Int(-64);
        writer.Int(63);
        Assert.Equal(3, writer.Length);
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0x80 })]
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x1F })]
    [InlineData(new byte[] { 0x80, 0x80, 0x80, 0x80, 0x80, 0x01 })]
    public void A_number_that_ends_too_early_or_runs_too_long_is_refused(byte[] bytes) =>
        Assert.Throws<WireException>(() => new ByteReader(bytes).UInt());

    [Fact]
    public void What_does_not_fit_is_refused()
    {
        Assert.Throws<WireException>(() => new ByteReader([200]).UInt(limit: 100));
        Assert.Throws<WireException>(() => new ByteReader([2]).Flag());
        Assert.Throws<WireException>(() => new ByteReader([5, (byte)'a']).Text(100));
        Assert.Throws<WireException>(() => new ByteReader([2, 0xC3, 0x28]).Text(100));
        Assert.Throws<WireException>(() => new ByteReader([1]).End());
    }

    [Fact]
    public void A_large_message_arrives_in_pieces_in_any_order()
    {
        var network = new MemoryNetwork(maxUnreliableSize: 100);
        var packets = new List<byte[]>();
        var client = network.Join();
        client.Received += (_, packet, _) => packets.Add(packet.ToArray());
        var message = Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray();
        var number = 0u;
        Pieces.Send(network.Host, 1, message, ref number, new ByteWriter(), new Traffic());
        client.Poll();

        Assert.True(packets.Count > 10);
        Assert.All(packets, packet => Assert.True(packet.Length <= 100));
        packets.Reverse();
        var collector = new PieceCollector();
        byte[]? whole = null;
        foreach (var packet in packets)
        {
            Assert.Null(whole);
            Assert.Equal((byte)MessageType.Piece, packet[0]);
            whole = collector.Add(packet.AsSpan(1));
        }
        Assert.Equal(message, whole);
    }

    [Fact]
    public void A_message_with_a_lost_piece_never_arrives_and_does_not_block_the_next()
    {
        var network = new MemoryNetwork(maxUnreliableSize: 100);
        var packets = new List<byte[]>();
        var client = network.Join();
        client.Received += (_, packet, _) => packets.Add(packet.ToArray());
        var number = 0u;
        var collector = new PieceCollector();
        for (var round = 0; round < 20; round++)
        {
            packets.Clear();
            var message = Enumerable.Range(0, 400).Select(i => (byte)(i + round)).ToArray();
            Pieces.Send(network.Host, 1, message, ref number, new ByteWriter(), new Traffic());
            client.Poll();
            var isBroken = round % 2 == 0;
            if (isBroken) packets.RemoveAt(2);
            var whole = packets.Select(packet => collector.Add(packet.AsSpan(1))).LastOrDefault(result => result is not null);
            Assert.Equal(isBroken ? null : message, whole);
        }
    }
}
