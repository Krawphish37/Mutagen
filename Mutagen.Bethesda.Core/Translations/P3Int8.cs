using System.Globalization;
using System.Runtime.Serialization;

namespace Noggog;

/// <summary>
/// Three signed bytes. The library that has P3UInt8 and P3Int16 has none for them, and the normals of the ground (LAND VNML)
/// are such: each part from -127 to 127, together of length 127.
/// </summary>
public struct P3Int8 : IEquatable<P3Int8>
{
    public static readonly P3Int8 Origin = new(0, 0, 0);
    public static readonly P3Int8 One = new(1, 1, 1);

    [DataMember]
    public sbyte X { get; set; }

    [DataMember]
    public sbyte Y { get; set; }

    [DataMember]
    public sbyte Z { get; set; }

    [IgnoreDataMember]
    public P3Int8 Point => this;

    public P3Int8(sbyte x, sbyte y, sbyte z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public static bool TryParse(string str, out P3Int8 ret, IFormatProvider? provider = null)
    {
        var split = str.Split(',');
        if (split.Length != 3
            || !sbyte.TryParse(split[0], NumberStyles.Any, provider, out var x)
            || !sbyte.TryParse(split[1], NumberStyles.Any, provider, out var y)
            || !sbyte.TryParse(split[2], NumberStyles.Any, provider, out var z))
        {
            ret = default;
            return false;
        }
        ret = new P3Int8(x, y, z);
        return true;
    }

    public override bool Equals(object? obj) => obj is P3Int8 rhs && Equals(rhs);

    public bool Equals(P3Int8 rhs) => X == rhs.X && Y == rhs.Y && Z == rhs.Z;

    public override int GetHashCode() => HashCode.Combine(X, Y, Z);

    public override string ToString() => $"{X}, {Y}, {Z}";

    public string ToString(IFormatProvider? provider) => $"{X.ToString(provider)}, {Y.ToString(provider)}, {Z.ToString(provider)}";

    public static bool operator ==(P3Int8 obj1, P3Int8 obj2) => obj1.Equals(obj2);

    public static bool operator !=(P3Int8 obj1, P3Int8 obj2) => !obj1.Equals(obj2);

    public static explicit operator P3Double(P3Int8 point) => new(point.X, point.Y, point.Z);
}
