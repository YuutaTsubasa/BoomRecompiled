namespace Boom.Ctr;

internal readonly record struct LcdTransfer(int Width, int Height, int Format)
{
    internal const string FILE_NAME = "transfer.bin", SOURCE = "transfer.comp", MODE = "transfer";
    internal const int BGR8 = 1, RGB565 = 2;
    internal static readonly LcdTransfer CRYSTAL = new(240, 400, BGR8);
    internal static readonly LcdTransfer FIRE = new(256, 512, RGB565);
    private const int BYTES_PER_PIXEL = 4;
    private const uint MAGIC = 0x31524658;

    internal const string COMPUTE = """
        #version 450
        layout(local_size_x=8, local_size_y=8) in;
        layout(binding=0) uniform sampler2D surface;
        layout(binding=1, rgba8) writeonly uniform image2D lcd;
        layout(push_constant) uniform Transfer { uint formatId; };

        void main(){
            ivec2 dst=ivec2(gl_GlobalInvocationID.xy);
            ivec2 size=imageSize(lcd);
            if(any(greaterThanEqual(dst,size))) return;
            // The LCD reads columns bottom first. PICA row zero is at the bottom of the render target.
            ivec2 src=ivec2(size.y-1-dst.y,textureSize(surface,0).y-1-dst.x);
            vec3 rgb=texelFetch(surface,src,0).rgb;
            if(formatId==2u){
                uvec3 bits=uvec3(round(rgb*255.))>>uvec3(3,2,3);
                rgb=vec3((bits<<uvec3(3,2,3)) | (bits>>uvec3(2,4,2)))/255.;
            }
            imageStore(lcd,dst,vec4(rgb,1.));
        }
        """;

    internal (int Y, int Rows, int ByteOffset) SourceWindow(int height)
    {
        var rows = Math.Min(height, Height);
        return (height - rows, rows, (Height - rows) * Width * BYTES_PER_PIXEL);
    }

    internal void Write(Stream output, byte[] top, byte[] bottom)
    {
        if (this != CRYSTAL && this != FIRE)
            throw new InvalidDataException("Unsupported LCD transfer.");

        if (top.Length != Width * Height * BYTES_PER_PIXEL || top.Length != bottom.Length)
            throw new InvalidDataException("Unexpected surface size.");

        using var writer = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(MAGIC);
        writer.Write(Width);
        writer.Write(Height);
        writer.Write(Format);
        writer.Write(top);
        writer.Write(bottom);
    }
}
