namespace Wizz.Application.Receipts;

using System.Globalization;
using System.Text;

/// <summary>
/// توليد رمز QR (وضع البايت، مستوى تصحيح M، الإصدارات 1 إلى 10) كرسم SVG داخل التطبيق،
/// دون أي حزمة خارجية. يُستخدم للرموز التعريفية على المستندات الأكبر من الإيصال.
/// </summary>
public static class QrCodeSvg
{
    private const int EccFormatBits = 0; // مستوى M
    private const int G15 = 0x537;
    private const int G15Mask = 0x5412;
    private const int G18 = 0x1F25;

    // لكل إصدار: (عدد الكتل، إجمالي الكلمات، كلمات البيانات) لكل مجموعة، بمستوى M.
    private static readonly (int Blocks, int Total, int Data)[][] RsBlocks =
    [
        [(1, 26, 16)],
        [(1, 44, 28)],
        [(1, 70, 44)],
        [(2, 50, 32)],
        [(2, 67, 43)],
        [(4, 43, 27)],
        [(4, 49, 31)],
        [(2, 60, 38), (2, 61, 39)],
        [(3, 58, 36), (2, 59, 37)],
        [(4, 69, 43), (1, 70, 44)]
    ];

    private static readonly int[][] AlignPositions =
    [
        [], [6, 18], [6, 22], [6, 26], [6, 30],
        [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]
    ];

    /// <summary>يبني SVG لرمز QR يحمل النص المحدد. يعيد سلسلة فارغة إن تجاوز السعة.</summary>
    public static string Build(string text, int sizeMm = 28)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var bytes = Encoding.UTF8.GetBytes(text);
        var version = ChooseVersion(bytes.Length);
        if (version is null)
            return string.Empty;

        var codewords = BuildCodewords(bytes, version.Value);
        var matrix = BuildMatrix(codewords, version.Value);
        return Render(matrix, sizeMm);
    }

    private static int? ChooseVersion(int byteCount)
    {
        for (var version = 1; version <= RsBlocks.Length; version++)
        {
            var dataCodewords = RsBlocks[version - 1].Sum(g => g.Blocks * g.Data);
            var countBits = version <= 9 ? 8 : 16;
            var neededBits = 4 + countBits + (byteCount * 8);
            if (neededBits <= dataCodewords * 8)
                return version;
        }
        return null;
    }

    private static byte[] BuildCodewords(byte[] data, int version)
    {
        var dataCodewords = RsBlocks[version - 1].Sum(g => g.Blocks * g.Data);
        var bits = new List<bool>(dataCodewords * 8);
        AppendBits(bits, 4, 4); // وضع البايت
        AppendBits(bits, data.Length, version <= 9 ? 8 : 16);
        foreach (var b in data)
            AppendBits(bits, b, 8);

        var capacityBits = dataCodewords * 8;
        AppendBits(bits, 0, Math.Min(4, capacityBits - bits.Count));
        while (bits.Count % 8 != 0)
            bits.Add(false);

        var bytes = new List<byte>(dataCodewords);
        for (var i = 0; i < bits.Count; i += 8)
        {
            byte value = 0;
            for (var j = 0; j < 8; j++)
                if (bits[i + j]) value |= (byte)(1 << (7 - j));
            bytes.Add(value);
        }
        for (var pad = 0xEC; bytes.Count < dataCodewords; pad = pad == 0xEC ? 0x11 : 0xEC)
            bytes.Add((byte)pad);

        // توزيع على الكتل، حساب التصحيح، ثم التداخل.
        var dataBlocks = new List<byte[]>();
        var eccBlocks = new List<byte[]>();
        var offset = 0;
        foreach (var group in RsBlocks[version - 1])
        {
            for (var b = 0; b < group.Blocks; b++)
            {
                var block = bytes.Skip(offset).Take(group.Data).ToArray();
                offset += group.Data;
                dataBlocks.Add(block);
                eccBlocks.Add(ComputeEcc(block, group.Total - group.Data));
            }
        }

        var result = new List<byte>();
        var maxData = dataBlocks.Max(b => b.Length);
        for (var i = 0; i < maxData; i++)
            foreach (var block in dataBlocks)
                if (i < block.Length) result.Add(block[i]);
        var maxEcc = eccBlocks.Max(b => b.Length);
        for (var i = 0; i < maxEcc; i++)
            foreach (var block in eccBlocks)
                result.Add(block[i]);
        return result.ToArray();
    }

    private static void AppendBits(List<bool> bits, int value, int count)
    {
        for (var i = count - 1; i >= 0; i--)
            bits.Add(((value >> i) & 1) == 1);
    }

    private static byte[] ComputeEcc(byte[] data, int degree)
    {
        var exp = new int[512];
        var log = new int[256];
        var x = 1;
        for (var i = 0; i < 8; i++)
        {
            exp[i] = x;
            log[x] = i;
            x <<= 1;
        }
        for (var i = 8; i < 512; i++)
        {
            x = exp[i - 1] << 1;
            if ((x & 0x100) != 0) x ^= 0x11D;
            exp[i] = x;
            if (i < 255) log[x] = i;
        }

        byte GfMul(int a, int b) => a == 0 || b == 0 ? (byte)0 : (byte)exp[log[a] + log[b]];

        // متعدد المولّد: ∏(x - α^i).
        var generator = new byte[degree + 1];
        generator[0] = 1;
        var degreeUsed = 0;
        for (var i = 0; i < degree; i++)
        {
            var next = new byte[degree + 1];
            for (var j = 0; j <= degreeUsed; j++)
            {
                next[j] ^= generator[j];
                next[j + 1] ^= GfMul(generator[j], (byte)exp[i]);
            }
            degreeUsed++;
            generator = next;
        }

        var remainder = new byte[degree];
        foreach (var b in data)
        {
            var factor = b ^ remainder[0];
            Array.Copy(remainder, 1, remainder, 0, degree - 1);
            remainder[degree - 1] = 0;
            for (var j = 0; j < degree; j++)
                remainder[j] ^= GfMul(generator[j + 1], factor);
        }
        return remainder;
    }

    private static bool?[,] BuildMatrix(byte[] codewords, int version)
    {
        var size = version * 4 + 17;
        var modules = new bool?[size, size];
        var function = new bool[size, size];

        void SetFunction(int row, int col, bool dark)
        {
            if (row < 0 || col < 0 || row >= size || col >= size) return;
            modules[row, col] = dark;
            function[row, col] = true;
        }

        // أنماط التموضع والفواصل.
        void Finder(int row, int col)
        {
            for (var r = -1; r <= 7; r++)
                for (var c = -1; c <= 7; c++)
                {
                    var dark = r is >= 0 and <= 6 && c is >= 0 and <= 6 &&
                               (r is 0 or 6 || c is 0 or 6 || r is >= 2 and <= 4 && c is >= 2 and <= 4);
                    SetFunction(row + r, col + c, dark);
                }
        }
        Finder(0, 0);
        Finder(0, size - 7);
        Finder(size - 7, 0);

        // خطوط التوقيت.
        for (var i = 8; i < size - 8; i++)
        {
            SetFunction(6, i, i % 2 == 0);
            SetFunction(i, 6, i % 2 == 0);
        }

        // أنماط المحاذاة.
        var positions = AlignPositions[version - 1];
        foreach (var row in positions)
            foreach (var col in positions)
            {
                if (row == 6 && col == 6 || row == 6 && col == size - 7 || row == size - 7 && col == 6)
                    continue;
                for (var r = -2; r <= 2; r++)
                    for (var c = -2; c <= 2; c++)
                        SetFunction(row + r, col + c,
                            r is -2 or 2 || c is -2 or 2 || r == 0 && c == 0);
            }

        PlaceTypeInfo(modules, function, size, 0, setDark: SetFunction);
        if (version >= 7)
            PlaceVersionInfo(modules, function, size, version, SetFunction);

        var bestMask = 0;
        var bestPenalty = int.MaxValue;
        for (var mask = 0; mask < 8; mask++)
        {
            var candidate = (bool?[,])modules.Clone();
            PlaceData(candidate, size, codewords, mask);
            var penalty = Penalty(candidate, size);
            if (penalty < bestPenalty)
            {
                bestPenalty = penalty;
                bestMask = mask;
            }
        }

        PlaceTypeInfo(modules, function, size, bestMask, SetFunction);
        PlaceData(modules, size, codewords, bestMask);
        return modules;
    }

    private static void PlaceTypeInfo(bool?[,] modules, bool[,] function, int size, int mask,
        Action<int, int, bool> setDark)
    {
        var data = (EccFormatBits << 3) | mask;
        var rem = data;
        for (var i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * G15);
        var bits = ((data << 10) | rem) ^ G15Mask;

        for (var i = 0; i < 15; i++)
        {
            var dark = ((bits >> i) & 1) == 1;
            if (i < 6) setDark(i, 8, dark);
            else if (i < 8) setDark(i + 1, 8, dark);
            else setDark(size - 15 + i, 8, dark);

            if (i < 8) setDark(8, size - i - 1, dark);
            else if (i < 9) setDark(8, 15 - i, dark);
            else setDark(8, 15 - i - 1, dark);
        }
        setDark(size - 8, 8, true);
    }

    private static void PlaceVersionInfo(bool?[,] modules, bool[,] function, int size, int version,
        Action<int, int, bool> setDark)
    {
        var rem = version;
        for (var i = 0; i < 12; i++) rem <<= 1;
        while (BitLength(rem) - BitLength(G18) >= 0)
            rem ^= G18 << (BitLength(rem) - BitLength(G18));
        var bits = (version << 12) | rem;

        for (var i = 0; i < 18; i++)
        {
            var dark = ((bits >> i) & 1) == 1;
            setDark(i / 3, i % 3 + size - 8 - 3, dark);
            setDark(i % 3 + size - 8 - 3, i / 3, dark);
        }
    }

    private static int BitLength(int value)
    {
        var length = 0;
        while (value != 0) { length++; value >>= 1; }
        return length;
    }

    private static void PlaceData(bool?[,] modules, int size, byte[] codewords, int mask)
    {
        var inc = -1;
        var row = size - 1;
        var bitIndex = 7;
        var byteIndex = 0;
        for (var col = size - 1; col > 0; col -= 2)
        {
            if (col == 6) col--;
            while (true)
            {
                for (var c = 0; c < 2; c++)
                {
                    var targetCol = col - c;
                    if (modules[row, targetCol] is not null) continue;
                    var dark = byteIndex < codewords.Length && ((codewords[byteIndex] >> bitIndex) & 1) == 1;
                    if (MaskApplies(mask, row, targetCol)) dark = !dark;
                    modules[row, targetCol] = dark;
                    bitIndex--;
                    if (bitIndex == -1) { byteIndex++; bitIndex = 7; }
                }
                row += inc;
                if (row < 0 || row >= size)
                {
                    row -= inc;
                    inc = -inc;
                    break;
                }
            }
        }
    }

    private static bool MaskApplies(int mask, int row, int col) => mask switch
    {
        0 => (row + col) % 2 == 0,
        1 => row % 2 == 0,
        2 => col % 3 == 0,
        3 => (row + col) % 3 == 0,
        4 => (row / 2 + col / 3) % 2 == 0,
        5 => row * col % 2 + row * col % 3 == 0,
        6 => (row * col % 2 + row * col % 3) % 2 == 0,
        7 => ((row + col) % 2 + row * col % 3) % 2 == 0,
        _ => false
    };

    private static int Penalty(bool?[,] modules, int size)
    {
        var score = 0;
        for (var i = 0; i < size; i++)
        {
            score += RunPenalty(Enumerable.Range(0, size).Select(c => modules[i, c] == true));
            score += RunPenalty(Enumerable.Range(0, size).Select(r => modules[r, i] == true));
        }
        for (var r = 0; r < size - 1; r++)
            for (var c = 0; c < size - 1; c++)
            {
                var v = modules[r, c] == true;
                if (v == modules[r, c + 1] == true && v == modules[r + 1, c] == true && v == modules[r + 1, c + 1] == true)
                    score += 3;
            }
        for (var r = 0; r < size; r++)
            for (var c = 0; c <= size - 11; c++)
            {
                var pattern = new[] { true, false, true, true, true, false, true, false, false, false, false };
                if (Enumerable.Range(0, 11).All(k => modules[r, c + k] == pattern[k])) score += 40;
                if (Enumerable.Range(0, 11).All(k => modules[c + k, r] == pattern[k])) score += 40;
            }
        var dark = 0;
        for (var r = 0; r < size; r++)
            for (var c = 0; c < size; c++)
                if (modules[r, c] == true) dark++;
        var total = size * size;
        var deviation = Math.Abs(dark * 100.0 / total - 50.0);
        score += (int)(deviation / 5) * 10;
        return score;
    }

    private static int RunPenalty(IEnumerable<bool> line)
    {
        var score = 0;
        var count = 0;
        var previous = false;
        var first = true;
        foreach (var value in line)
        {
            if (first || value == previous) { count++; first = false; }
            else
            {
                if (count >= 5) score += 3 + (count - 5);
                count = 1;
            }
            previous = value;
        }
        if (count >= 5) score += 3 + (count - 5);
        return score;
    }

    private static string Render(bool?[,] modules, int sizeMm)
    {
        var size = modules.GetLength(0);
        var quiet = 4;
        var dimension = size + quiet * 2;
        var svg = new StringBuilder();
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"")
           .Append(sizeMm.ToString(CultureInfo.InvariantCulture)).Append("mm\" height=\"")
           .Append(sizeMm.ToString(CultureInfo.InvariantCulture)).Append("mm\" viewBox=\"0 0 ")
           .Append(dimension.ToString(CultureInfo.InvariantCulture)).Append(' ')
           .Append(dimension.ToString(CultureInfo.InvariantCulture))
           .Append("\" shape-rendering=\"crispEdges\" role=\"img\"><rect width=\"100%\" height=\"100%\" fill=\"#fff\"/><path fill=\"#000\" d=\"");
        for (var row = 0; row < size; row++)
            for (var col = 0; col < size; col++)
                if (modules[row, col] == true)
                    svg.Append('M').Append((col + quiet).ToString(CultureInfo.InvariantCulture))
                       .Append(' ').Append((row + quiet).ToString(CultureInfo.InvariantCulture))
                       .Append("h1v1h-1z");
        svg.Append("\"/></svg>");
        return svg.ToString();
    }
}
