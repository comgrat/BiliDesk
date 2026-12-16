using System.Text;
using BiliDesk.Models;

namespace BiliDesk.Helpers;

/// <summary>
/// Zero-dependency Protobuf wire decoder for Bilibili's DmSegMobileReply (seg.so).
/// Message DmSegMobileReply { repeated DanmakuElem elems = 1; }
/// Message DanmakuElem {
///   int64 id = 1;
///   int32 progress = 2;    // milliseconds
///   int32 mode = 3;
///   int32 fontsize = 4;
///   uint32 color = 5;
///   string midHash = 6;
///   string content = 7;
///   int64 ctime = 8;
///   int32 weight = 9;
/// }
/// </summary>
public sealed class DanmakuViewMeta
{
    public int SegmentTotal { get; set; }
    public List<string> SpecialDmUrls { get; } = [];
}

public static class ProtobufDanmakuDecoder
{
    public static DanmakuViewMeta DecodeViewReply(ReadOnlySpan<byte> data)
    {
        var meta = new DanmakuViewMeta();
        int pos = 0;

        while (pos < data.Length)
        {
            if (!TryReadVarint(data, ref pos, out var tag)) break;
            var fieldNumber = (int)(tag >> 3);
            var wireType = (int)(tag & 0x07);

            if (fieldNumber == 4 && wireType == 2)
            {
                if (!TryReadVarint(data, ref pos, out var len)) break;
                int length = (int)len;
                if (length < 0 || pos + length > data.Length) break;
                meta.SegmentTotal = DecodeSegmentTotal(data.Slice(pos, length));
                pos += length;
            }
            else if (fieldNumber == 6 && wireType == 2)
            {
                if (!TryReadVarint(data, ref pos, out var len)) break;
                int length = (int)len;
                if (length < 0 || pos + length > data.Length) break;
                var url = Encoding.UTF8.GetString(data.Slice(pos, length)).Trim();
                if (!string.IsNullOrEmpty(url))
                {
                    meta.SpecialDmUrls.Add(url);
                }
                pos += length;
            }
            else
            {
                if (!SkipField(data, ref pos, wireType)) break;
            }
        }

        return meta;
    }

    private static int DecodeSegmentTotal(ReadOnlySpan<byte> data)
    {
        int pos = 0;
        int total = 0;
        while (pos < data.Length)
        {
            if (!TryReadVarint(data, ref pos, out var tag)) break;
            var fieldNumber = (int)(tag >> 3);
            var wireType = (int)(tag & 0x07);
            if (fieldNumber == 2 && wireType == 0)
            {
                if (TryReadVarint(data, ref pos, out var v)) total = (int)v;
            }
            else
            {
                if (!SkipField(data, ref pos, wireType)) break;
            }
        }
        return total;
    }

    public static List<DanmakuItem> DecodeSegment(ReadOnlySpan<byte> data)
    {
        var list = new List<DanmakuItem>();
        int pos = 0;

        while (pos < data.Length)
        {
            if (!TryReadVarint(data, ref pos, out var tag)) break;
            var fieldNumber = (int)(tag >> 3);
            var wireType = (int)(tag & 0x07);

            if (fieldNumber == 1 && wireType == 2)
            {
                if (!TryReadVarint(data, ref pos, out var len)) break;
                int length = (int)len;
                if (length < 0 || pos + length > data.Length) break;

                var elem = DecodeElement(data.Slice(pos, length));
                if (!string.IsNullOrWhiteSpace(elem.Content))
                {
                    list.Add(elem);
                }
                pos += length;
            }
            else
            {
                if (!SkipField(data, ref pos, wireType)) break;
            }
        }

        return list;
    }

    private static DanmakuItem DecodeElement(ReadOnlySpan<byte> data)
    {
        var item = new DanmakuItem();
        int pos = 0;

        while (pos < data.Length)
        {
            if (!TryReadVarint(data, ref pos, out var tag)) break;
            var fieldNumber = (int)(tag >> 3);
            var wireType = (int)(tag & 0x07);

            switch (fieldNumber)
            {
                case 1 when wireType == 0:
                    if (TryReadVarint(data, ref pos, out var id)) item.Id = (long)id;
                    break;
                case 2 when wireType == 0:
                    if (TryReadVarint(data, ref pos, out var progress)) item.TimeSeconds = progress / 1000.0;
                    break;
                case 3 when wireType == 0:
                    if (TryReadVarint(data, ref pos, out var mode)) item.Mode = (int)mode;
                    break;
                case 4 when wireType == 0:
                    if (TryReadVarint(data, ref pos, out var fontSize)) item.FontSize = (int)fontSize;
                    break;
                case 5 when wireType == 0:
                    if (TryReadVarint(data, ref pos, out var color)) item.Color = (uint)color;
                    break;
                case 7 when wireType == 2:
                    if (TryReadVarint(data, ref pos, out var strLen))
                    {
                        int length = (int)strLen;
                        if (length >= 0 && pos + length <= data.Length)
                        {
                            item.Content = Encoding.UTF8.GetString(data.Slice(pos, length));
                            pos += length;
                        }
                        else return item;
                    }
                    break;
                case 8 when wireType == 0:
                    if (TryReadVarint(data, ref pos, out var ctime)) item.SendTime = (long)ctime;
                    break;
                case 9 when wireType == 0:
                    if (TryReadVarint(data, ref pos, out var weight)) item.Weight = (int)weight;
                    break;
                case 11 when wireType == 0:
                    if (TryReadVarint(data, ref pos, out var pool)) item.Pool = (int)pool;
                    break;
                default:
                    if (!SkipField(data, ref pos, wireType)) return item;
                    break;
            }
        }

        return item;
    }

    private static bool TryReadVarint(ReadOnlySpan<byte> data, ref int pos, out ulong value)
    {
        value = 0;
        int shift = 0;
        while (pos < data.Length && shift < 64)
        {
            byte b = data[pos++];
            value |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return true;
            shift += 7;
        }
        return false;
    }

    private static bool SkipField(ReadOnlySpan<byte> data, ref int pos, int wireType)
    {
        switch (wireType)
        {
            case 0:
                return TryReadVarint(data, ref pos, out _);
            case 1:
                pos += 8;
                return pos <= data.Length;
            case 2:
                if (!TryReadVarint(data, ref pos, out var len)) return false;
                pos += (int)len;
                return pos <= data.Length;
            case 5:
                pos += 4;
                return pos <= data.Length;
            default:
                return false;
        }
    }
}
