using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using PharmaChat.Domain.Common;

namespace PharmaChat.Domain.Orders;

public sealed class PaymentImageAsset : ITenantOwned
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ConversationId { get; private set; }
    public byte[] Png { get; private set; } = [];
    public string Sha256 { get; private set; } = "";
    public int Width { get; private set; }
    public int Height { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static PaymentImageAsset Create(Guid tenant, Guid conversation, byte[] png)
    {
        if (tenant == Guid.Empty || conversation == Guid.Empty) throw new ArgumentException("Invalid image owner.");
        var (width, height) = ValidatePng(png);
        return new() { Id = Guid.NewGuid(), TenantId = tenant, ConversationId = conversation, Png = png.ToArray(),
            Sha256 = Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant(), Width = width, Height = height, CreatedAt = DateTimeOffset.UtcNow };
    }

    // Only bounded, non-interlaced 8-bit grayscale/RGB/RGBA output from a server renderer is accepted.
    private static (int Width, int Height) ValidatePng(byte[] png)
    {
        if (png.Length is < 57 or > 1048576 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new ArgumentException("Invalid PNG.");
        int offset = 8, width = 0, height = 0, channels = 0;
        bool ended = false, dataEnded = false;
        using var compressed = new MemoryStream();
        while (offset <= png.Length - 12)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset));
            if (length > png.Length - offset - 12) throw new ArgumentException("Invalid PNG chunk.");
            var type = System.Text.Encoding.ASCII.GetString(png, offset + 4, 4);
            var chunk = png.AsSpan(offset + 4, checked((int)length + 4));
            uint crc = 0xffffffff;
            foreach (var value in chunk) { crc ^= value; for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xedb88320u : 0); }
            if (~crc != BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 8 + (int)length))) throw new ArgumentException("Invalid PNG checksum.");
            if (offset == 8 && type != "IHDR") throw new ArgumentException("Missing PNG header.");
            if (type == "IHDR")
            {
                if (offset != 8 || length != 13) throw new ArgumentException("Invalid PNG header.");
                var rawWidth = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 8));
                var rawHeight = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 12));
                if (rawWidth > 2048 || rawHeight > 2048) throw new ArgumentException("PNG dimensions too large.");
                width = (int)rawWidth; height = (int)rawHeight;
                channels = png[offset + 17] switch { 0 => 1, 2 => 3, 6 => 4, _ => 0 };
                if (width is < 1 or > 2048 || height is < 1 or > 2048 || channels == 0 || png[offset + 16] != 8 ||
                    png[offset + 18] != 0 || png[offset + 19] != 0 || png[offset + 20] != 0) throw new ArgumentException("Unsupported PNG profile.");
            }
            else if (type == "IDAT")
            {
                if (dataEnded) throw new ArgumentException("Invalid PNG data order.");
                compressed.Write(png, offset + 8, (int)length);
            }
            else
            {
                if (compressed.Length > 0) dataEnded = true;
                if (type == "IEND") { ended = length == 0 && offset + 12 == png.Length; break; }
                if (type != "PLTE" && (png[offset + 4] & 32) == 0) throw new ArgumentException("Unsupported PNG chunk.");
            }
            offset += checked((int)length + 12);
        }
        if (!ended || compressed.Length == 0) throw new ArgumentException("Incomplete PNG.");
        compressed.Position = 0;
        try
        {
            using var decoded = new ZLibStream(compressed, CompressionMode.Decompress);
            var row = new byte[width * channels + 1];
            for (var y = 0; y < height; y++) { decoded.ReadExactly(row); if (row[0] > 4) throw new ArgumentException("Invalid PNG filter."); }
            if (decoded.ReadByte() != -1) throw new ArgumentException("Excess PNG pixels.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException) { throw new ArgumentException("Invalid PNG data.", ex); }
        return (width, height);
    }
}
