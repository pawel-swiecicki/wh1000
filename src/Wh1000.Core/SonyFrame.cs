using System.Buffers.Binary;

namespace Wh1000;

enum MessageType : byte { Ack = 0x01, Command1 = 0x0C, Command2 = 0x0E }

/// <summary>
/// Ramka: 3E | escape(typ, sekwencja, długość BE32, dane, suma) | 3C.
/// Suma kontrolna to suma bajtów od typu do końca danych, mod 256.
/// </summary>
sealed record SonyFrame(MessageType Type, byte Sequence, byte[] Payload)
{
    public const byte Start = 0x3E, End = 0x3C, Escape = 0x3D;
    const int Overhead = 7; // typ + sekwencja + długość + suma

    public byte[] Encode()
    {
        var body = new byte[Payload.Length + Overhead];
        body[0] = (byte)Type;
        body[1] = Sequence;
        BinaryPrimitives.WriteInt32BigEndian(body.AsSpan(2), Payload.Length);
        Payload.CopyTo(body, 6);
        body[^1] = Checksum(body.AsSpan(0, body.Length - 1));

        var wire = new List<byte>(body.Length + 4) { Start };
        foreach (var b in body)
        {
            if (b is Start or End or Escape)
            {
                wire.Add(Escape);
                wire.Add((byte)(b & 0xEF));
            }
            else wire.Add(b);
        }
        wire.Add(End);
        return [.. wire];
    }

    /// <summary>Dekoduje wnętrze ramki, już bez znaczników i sekwencji escape.</summary>
    public static SonyFrame? Decode(ReadOnlySpan<byte> body)
    {
        if (body.Length < Overhead
            || BinaryPrimitives.ReadInt32BigEndian(body[2..]) != body.Length - Overhead
            || Checksum(body[..^1]) != body[^1])
            return null;
        return new SonyFrame((MessageType)body[0], body[1], body[6..^1].ToArray());
    }

    static byte Checksum(ReadOnlySpan<byte> data)
    {
        byte sum = 0;
        foreach (var b in data) sum = unchecked((byte)(sum + b));
        return sum;
    }
}

/// <summary>Składa ramki ze strumienia bajtów (RFCOMM nie zachowuje granic wiadomości).</summary>
sealed class FrameParser
{
    readonly List<byte> _body = [];
    bool _inside, _escaped;

    public IEnumerable<SonyFrame> Feed(byte[] buffer, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var b = buffer[i];
            if (b == SonyFrame.Start)
            {
                _body.Clear();
                _inside = true;
                _escaped = false;
            }
            else if (!_inside) continue;
            else if (b == SonyFrame.End)
            {
                _inside = false;
                if (SonyFrame.Decode(_body.ToArray()) is { } frame) yield return frame;
            }
            else if (b == SonyFrame.Escape) _escaped = true;
            else
            {
                _body.Add(_escaped ? (byte)(b | 0x10) : b);
                _escaped = false;
            }
        }
    }
}
