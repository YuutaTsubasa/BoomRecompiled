using System.Numerics;
using Boom.Remake.Assets;
using SDL;

namespace Boom.Remake.Display;

internal interface IHandheldScene
{
    double MaterialSeconds { set; }
    void Begin(int width, int height, Matrix4x4 view, Matrix4x4 projection);
    void Silhouette(HandheldDepth.MaskMesh[] meshes);
    void BurrowMask(HandheldDepth.MaskMesh[] meshes);
    void Mesh(CookedModels models, uint material, Vector3[] positions, SDL_Vertex[] attributes, int[] indices,
        Matrix4x4 model, Vector3 center, float? cutZ = null, bool reticle = false, bool withinBurrow = false,
        Vector3[]? normals = null, HandheldDepth.Lighting? lights = null);
}
