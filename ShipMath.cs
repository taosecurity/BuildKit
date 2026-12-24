// Positions and turns in a ship's space: +y is the bow, +x is starboard, +z is up.
using Mutagen.Bethesda.Starfield;
using Noggog;

namespace BuildKit;

/// <summary>Where something is in a ship: a point p of it is at Position + Scale * (Turn * p). Turn is a 3x3 matrix, by rows.</summary>
public sealed record ShipPlace(double[,] Turn, double[] Position, double Scale)
{
    /// <summary>From a position and a rotation as plugins and saves store them: radians about x, y and z. They turn
    /// clockwise, about z first, then y, then x, as pieces of the game's own ships and buildings that are turned about two axes show.</summary>
    internal static ShipPlace At(P3Float position, P3Float rotation, double scale = 1)
    {
        var ((sx, cx), (sy, cy), (sz, cz)) = (Math.SinCos(rotation.X), Math.SinCos(rotation.Y), Math.SinCos(rotation.Z));
        return new(new[,]
        {
            { cy * cz, cy * sz, -sy },
            { sx * sy * cz - cx * sz, sx * sy * sz + cx * cz, sx * cy },
            { cx * sy * cz + sx * sz, cx * sy * sz - sx * cz, cx * cy },
        }, [position.X, position.Y, position.Z], scale);
    }

    /// <summary>Where the point x, y, z of the thing is in the ship.</summary>
    public double[] Apply(double x, double y, double z)
    {
        var p = new double[3];
        for (var r = 0; r < 3; r++) p[r] = Position[r] + Scale * (Turn[r, 0] * x + Turn[r, 1] * y + Turn[r, 2] * z);
        return p;
    }

    /// <summary>The place of something inside this: a model in a pack-in, a pack-in in a part.</summary>
    internal ShipPlace Of(ShipPlace inner)
    {
        var turn = new double[3, 3];
        for (var r = 0; r < 3; r++)
            for (var c = 0; c < 3; c++)
                for (var k = 0; k < 3; k++) turn[r, c] += Turn[r, k] * inner.Turn[k, c];
        return new(turn, Apply(inner.Position[0], inner.Position[1], inner.Position[2]), Scale * inner.Scale);
    }
}

/// <summary>A box that grows around other boxes.</summary>
internal sealed class ShipBox
{
    public double[] Low { get; } = [double.MaxValue, double.MaxValue, double.MaxValue];
    public double[] High { get; } = [double.MinValue, double.MinValue, double.MinValue];
    public bool Any { get; private set; }

    public void Add(IObjectBoundsGetter box, ShipPlace place)
    {
        Any = true;
        for (var corner = 0; corner < 8; corner++)
        {
            var p = place.Apply((corner & 1) == 0 ? box.First.X : box.Second.X, (corner & 2) == 0 ? box.First.Y : box.Second.Y, (corner & 4) == 0 ? box.First.Z : box.Second.Z);
            for (var k = 0; k < 3; k++) (Low[k], High[k]) = (Math.Min(Low[k], p[k]), Math.Max(High[k], p[k]));
        }
    }

    public ObjectBounds Bounds() => Any
        ? new() { First = new((float)Low[0], (float)Low[1], (float)Low[2]), Second = new((float)High[0], (float)High[1], (float)High[2]) }
        : new();
}
