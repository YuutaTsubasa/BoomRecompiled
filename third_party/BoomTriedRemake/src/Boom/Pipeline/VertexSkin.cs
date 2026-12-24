using System.Numerics;

namespace Boom.Remake.Assets;

public readonly record struct VertexSkin(int A, int B, int C, int D, Vector4 Weights)
{
    public Vector3 Apply(Vector3 position, Matrix4x4[] pose) =>
        Vector3.Transform(position, pose[A]) * Weights.X + Vector3.Transform(position, pose[B]) * Weights.Y
        + Vector3.Transform(position, pose[C]) * Weights.Z + Vector3.Transform(position, pose[D]) * Weights.W;

    public Vector3 ApplyNormal(Vector3 normal, Matrix4x4[] pose) =>
        Vector3.TransformNormal(normal, pose[A]) * Weights.X + Vector3.TransformNormal(normal, pose[B]) * Weights.Y
        + Vector3.TransformNormal(normal, pose[C]) * Weights.Z + Vector3.TransformNormal(normal, pose[D]) * Weights.W;
}
