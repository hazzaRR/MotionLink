using System.Numerics;
using Microsoft.Maui.Graphics;
using MotionLink.Models;

namespace MotionLink.Views;

internal sealed class ClubReplayDrawable : IDrawable
{
    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(-0.4f, -0.65f, 1));
    private static readonly Face[] Club = CreateClub();
    private static readonly Color Ghost = Color.FromArgb("#C091E7");
    private static readonly Color Flight = Color.FromArgb("#FFBC58");

    public Quaternion Orientation { get; set; } = Quaternion.Identity;
    public Quaternion? GhostOrientation { get; set; }
    public ReplayShot? Shot { get; set; }
    public float ShotProgress { get; set; }
    public bool ShowCurrent { get; set; } = true;
    public bool SideView { get; set; }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var view = Vector3.Normalize(SideView ? new Vector3(1, 0.08f, 0.3f) : new Vector3(0.42f, -1, 0.58f));
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, view));
        var up = Vector3.Cross(view, right);
        var scale = MathF.Min(dirtyRect.Width, dirtyRect.Height) / 3.05f;
        var center = dirtyRect.Center;

        Vector2 ProjectOffset(Vector3 vertex)
        {
            float perspective = 4.8f / (4.8f - Vector3.Dot(vertex, view));
            return new Vector2(Vector3.Dot(vertex, right), -Vector3.Dot(vertex, up)) * perspective;
        }

        if (Shot is { } availableShot)
        {
            // Keep the whole illustrative arc in frame for either camera angle.
            var extent = Vector2.Zero;
            for (int step = 0; step <= 16; step++)
                extent = Vector2.Max(extent, Vector2.Abs(ProjectOffset(availableShot.PositionAt(step / 16f))));
            scale = MathF.Min(scale, MathF.Min(dirtyRect.Width * 0.45f / MathF.Max(extent.X, 0.1f),
                dirtyRect.Height * 0.43f / MathF.Max(extent.Y, 0.1f)));
        }

        PointF Project(Vector3 vertex)
        {
            var offset = ProjectOffset(vertex) * scale;
            return new PointF(center.X + offset.X, center.Y + offset.Y);
        }

        canvas.StrokeColor = Color.FromArgb("#58829F").WithAlpha(0.34f);
        canvas.StrokeSize = 1;
        for (int line = -4; line <= 4; line++)
        {
            float offset = line * 0.31f;
            DrawLine(Project(new Vector3(-1.24f, offset, 0)), Project(new Vector3(1.24f, offset, 0)));
            DrawLine(Project(new Vector3(offset, -1.24f, 0)), Project(new Vector3(offset, 1.24f, 0)));
        }

        canvas.FillColor = Color.FromArgb("#4CA9CB");
        canvas.FillCircle(center.X, center.Y, 4);

        if (GhostOrientation is Quaternion ghost)
            DrawClub(ghost, isGhost: true);
        if (ShowCurrent)
            DrawClub(Orientation, isGhost: false);
        if (Shot is { } shot)
            DrawShot(shot);

        void DrawClub(Quaternion orientation, bool isGhost)
        {
            var visible = new List<(Face Face, Vector3 Normal, float Depth)>(Club.Length);
            foreach (var face in Club)
            {
                var normal = Vector3.Transform(face.Normal, orientation);
                var faceCenter = Vector3.Transform(face.Center, orientation);
                if (Vector3.Dot(normal, view * 4.8f - faceCenter) > 0)
                    visible.Add((face, normal, Vector3.Dot(faceCenter, view)));
            }

            visible.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            foreach (var (face, normal, _) in visible)
            {
                var path = new PathF();
                var first = Project(Vector3.Transform(face.Vertices[0], orientation));
                path.MoveTo(first.X, first.Y);
                for (int index = 1; index < face.Vertices.Length; index++)
                {
                    var point = Project(Vector3.Transform(face.Vertices[index], orientation));
                    path.LineTo(point.X, point.Y);
                }
                path.Close();

                float shade = 0.62f + 0.38f * MathF.Max(0, Vector3.Dot(normal, Light));
                var material = isGhost ? Ghost : face.Material;
                canvas.FillColor = new Color(material.Red * shade, material.Green * shade, material.Blue * shade,
                    isGhost ? 0.58f : 1);
                canvas.FillPath(path);
            }
        }

        void DrawShot(ReplayShot shot)
        {
            const int segments = 28;
            if (ShotProgress > 0)
            {
                canvas.StrokeSize = 1.5f;
                canvas.StrokeColor = Flight.WithAlpha(0.45f);
                for (int index = 0; index < segments; index += 2)
                    DrawLine(Project(shot.PositionAt(index / (float)segments)),
                        Project(shot.PositionAt((index + 1) / (float)segments)));

                canvas.StrokeColor = Flight;
                int travelled = (int)MathF.Ceiling(ShotProgress * segments);
                for (int index = 0; index < travelled; index++)
                    DrawLine(Project(shot.PositionAt(index / (float)segments)),
                        Project(shot.PositionAt(MathF.Min((index + 1) / (float)segments, ShotProgress))));
            }

            var ball = Project(shot.PositionAt(ShotProgress));
            canvas.FillColor = Color.FromArgb("#516477");
            canvas.FillCircle(ball.X, ball.Y, 5);
            canvas.FillColor = Color.FromArgb("#F8FBFF");
            canvas.FillCircle(ball.X, ball.Y, 4);
            canvas.FillColor = Color.FromArgb("#D5E2ED");
            canvas.FillCircle(ball.X + 0.8f, ball.Y + 0.8f, 1.4f);
        }

        void DrawLine(PointF from, PointF to) => canvas.DrawLine(from.X, from.Y, to.X, to.Y);
    }

    private static Face[] CreateClub()
    {
        var faces = new List<Face>();
        AddTube(0, 0.28f, 0.039f, 0.029f, Color.FromArgb("#376779"));
        AddTube(0.28f, 1.035f, 0.016f, 0.010f, Color.FromArgb("#D9E5EC"));
        AddTube(1.035f, 1.125f, 0.021f, 0.032f, Color.FromArgb("#A3BAC8"));

        Vector2[] headProfile =
        [
            new(1.064f, -0.036f), new(1.118f, -0.057f), new(1.213f, -0.017f),
            new(1.254f, 0.235f), new(1.231f, 0.295f), new(1.163f, 0.309f),
            new(1.095f, 0.25f), new(1.075f, 0.092f)
        ];
        var outline = RoundCorners(headProfile);
        var back = Ring(0.75f, -0.049f);
        var lowerBevel = Ring(0.97f, -0.032f);
        var upperBevel = Ring(1, 0.015f);
        var face = Ring(0.89f, 0.040f);
        faces.Add(new Face(Color.FromArgb("#718D9F"), back.Reverse().ToArray()));
        faces.Add(new Face(Color.FromArgb("#C2D3DE"), face));
        Connect(back, lowerBevel, Color.FromArgb("#829EAF"));
        Connect(lowerBevel, upperBevel, Color.FromArgb("#99B3C2"));
        Connect(upperBevel, face, Color.FromArgb("#E0EEF3"));

        for (int groove = 0; groove < 5; groove++)
        {
            float x = 1.121f + groove * 0.017f;
            float heel = 0.055f + Math.Max(0, groove - 2) * 0.007f;
            float toe = 0.242f - Math.Max(0, 2 - groove) * 0.014f;
            faces.Add(new Face(Color.FromArgb("#526F80"),
                [HeadPoint(x, heel, 0.042f), HeadPoint(x + 0.0033f, heel, 0.042f),
                 HeadPoint(x + 0.0033f, toe, 0.042f), HeadPoint(x, toe, 0.042f)]));
        }

        return [.. faces];

        Vector3[] Ring(float size, float depth) => outline.Select(point =>
        {
            var center = new Vector2(1.155f, 0.13f);
            var inset = center + (point - center) * size;
            return HeadPoint(inset.X, inset.Y, depth);
        }).ToArray();

        void Connect(Vector3[] start, Vector3[] end, Color color)
        {
            for (int index = 0; index < start.Length; index++)
            {
                int next = (index + 1) % start.Length;
                faces.Add(new Face(color, [start[index], start[next], end[next], end[index]]));
            }
        }

        void AddTube(float from, float to, float radiusFrom, float radiusTo, Color color)
        {
            const int sides = 12;
            var start = new Vector3[sides];
            var end = new Vector3[sides];
            for (int index = 0; index < sides; index++)
            {
                float angle = MathF.Tau * index / sides;
                float y = MathF.Cos(angle);
                float z = MathF.Sin(angle);
                start[index] = new Vector3(from, y * radiusFrom, z * radiusFrom);
                end[index] = new Vector3(to, y * radiusTo, z * radiusTo);
            }

            faces.Add(new Face(color, start.Reverse().ToArray()));
            faces.Add(new Face(color, end));
            Connect(start, end, color);
        }
    }

    private static Vector3 HeadPoint(float x, float y, float depth) => new(x, y, depth + (x - 1.155f) * 0.24f);

    private static Vector2[] RoundCorners(Vector2[] outline)
    {
        var rounded = new List<Vector2>(outline.Length * 4);
        for (int index = 0; index < outline.Length; index++)
        {
            var corner = outline[index];
            var enter = Vector2.Lerp(corner, outline[(index + outline.Length - 1) % outline.Length], 0.25f);
            var leave = Vector2.Lerp(corner, outline[(index + 1) % outline.Length], 0.25f);
            for (int step = 0; step < 4; step++)
            {
                float t = step / 3f;
                rounded.Add(Vector2.Lerp(Vector2.Lerp(enter, corner, t), Vector2.Lerp(corner, leave, t), t));
            }
        }
        return [.. rounded];
    }

    private sealed record Face(Color Material, Vector3[] Vertices)
    {
        public Vector3 Center { get; } = Vertices.Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex) / Vertices.Length;
        public Vector3 Normal { get; } = Vector3.Normalize(Vector3.Cross(Vertices[1] - Vertices[0], Vertices[2] - Vertices[0]));
    }
}

internal readonly record struct ReplayShot(Vector3 Contact, Vector3 Direction)
{
    public const double Duration = 0.92;

    public static ReplayShot Create(SwingReplay replay, double impact)
    {
        var faceCenter = new Vector3(1.164f, 0.145f, 0.069f);
        var orientation = replay.OrientationAt(impact);
        var contact = Vector3.Transform(faceCenter, orientation);
        var beforeImpact = Vector3.Transform(faceCenter, replay.OrientationAt(impact - 0.045));
        var direction = contact - beforeImpact;
        direction.Z = 0;
        if (direction.LengthSquared() < 0.0001f)
        {
            direction = Vector3.Transform(Vector3.UnitZ, orientation);
            direction.Z = 0;
        }
        direction = direction.LengthSquared() >= 0.0001f ? Vector3.Normalize(direction) : Vector3.UnitY;

        return new ReplayShot(contact, direction);
    }

    public Vector3 PositionAt(float progress) =>
        Contact + Direction * (1.45f * progress) + Vector3.UnitZ * (2.7f * progress * (1 - progress));
}
