using System.Security.Cryptography;
using System.Text;

namespace OBK.Verification;

internal static class PdfFixture
{
    private static readonly byte[] Padding = Convert.FromHexString(
        "28BF4E5E4E758A4164004E56FFFA01082E2E00B6D0683E802F0CA9FE6453697A");

    internal static byte[] Create(int count = 2, bool passwordProtected = false)
    {
        var owner = Rc4(MD5.HashData(Pad("fictional-owner"))[..5], Pad("sample"));
        var identifier = Encoding.ASCII.GetBytes("OBK-fictional-id");
        var key = MD5.HashData([.. Pad("sample"), .. owner, 252, 255, 255, 255, .. identifier])[..5];
        var font = 3 + count * 2;
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(" ", Enumerable.Range(0, count).Select(i => $"{3 + i * 2} 0 R"))}] /Count {count} >>"
        };
        for (var index = 0; index < count; index++)
        {
            var wide = index % 2 == 1;
            var objectId = 4 + index * 2;
            var content = Encoding.ASCII.GetBytes(
                $"{(wide ? "0 0 1" : "1 0 0")} rg 20 20 {(wide ? "360 260" : "260 360")} re f\n" +
                $"0 0 0 rg BT /F1 18 Tf 30 180 Td (Fictional PDF page {index + 1}) Tj ET\n");
            if (passwordProtected)
                content = Rc4(MD5.HashData([.. key, (byte)objectId, (byte)(objectId >> 8), (byte)(objectId >> 16), 0, 0])[..10], content);
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {(wide ? "400 300" : "300 400")}] " +
                $"/Resources << /Font << /F1 {font} 0 R >> >> /Contents {objectId} 0 R >>");
            objects.Add($"<< /Length {content.Length} >>\nstream\n{Encoding.Latin1.GetString(content)}\nendstream");
        }
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        if (passwordProtected)
            objects.Add($"<< /Filter /Standard /V 1 /R 2 /Length 40 /P -4 /O <{Convert.ToHexString(owner)}> " +
                $"/U <{Convert.ToHexString(Rc4(key, Padding))}> >>");
        var text = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var index = 0; index < objects.Count; index++)
        {
            offsets.Add(text.Length);
            text.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        var xref = text.Length;
        text.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) text.Append($"{offset:0000000000} 00000 n \n");
        text.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R");
        if (passwordProtected)
            text.Append($" /Encrypt {objects.Count} 0 R /ID [<{Convert.ToHexString(identifier)}> <{Convert.ToHexString(identifier)}>]");
        text.Append($" >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    private static byte[] Pad(string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value);
        return [.. bytes, .. Padding.Take(32 - bytes.Length)];
    }

    // Legacy PDF encryption is used only to generate an interoperable fictional password fixture.
    private static byte[] Rc4(byte[] key, byte[] input)
    {
        var state = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        int i = 0, j = 0;
        for (; i < 256; i++)
        {
            j = (j + state[i] + key[i % key.Length]) & 255;
            (state[i], state[j]) = (state[j], state[i]);
        }
        i = j = 0;
        var result = new byte[input.Length];
        for (var index = 0; index < input.Length; index++)
        {
            i = (i + 1) & 255;
            j = (j + state[i]) & 255;
            (state[i], state[j]) = (state[j], state[i]);
            result[index] = (byte)(input[index] ^ state[(state[i] + state[j]) & 255]);
        }
        return result;
    }
}
