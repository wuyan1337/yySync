using System;
using QRCoder;
namespace MusicRpc.Ui;
internal static class QrCells
{
    public static bool[][] Build(string text)
    {
        if (text.Length == 0) return [];
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var rows = data.ModuleMatrix;
        var first = rows.Count;
        var last = -1;
        foreach (var row in rows)
        {
            for (var x = 0; x < row.Length; x++)
            {
                if (!row[x]) continue;
                first = Math.Min(first, x);
                last = Math.Max(last, x);
            }
        }
        if (last < first) return [];
        var size = last - first + 1;
        var cells = new bool[size][];
        for (var y = 0; y < size; y++)
        {
            cells[y] = new bool[size];
            for (var x = 0; x < size; x++) cells[y][x] = rows[y + first][x + first];
        }
        return cells;
    }
}
