import Foundation
import Metal

// The host has already converted the synthetic shaders to Metal with a Y flip.
let width = 64, height = 48
let texels: [UInt8] = [
    230, 17, 65, 255,   15, 209, 72, 192,
    28, 74, 243, 128,   245, 170, 9, 127
]
let triangle: [Float] = [
    -1, -1, 0, 1,  0, 0, 0, 0,
     3, -1, 0, 1,  2, 0, 0, 0,
    -1,  3, 0, 1,  0, 2, 0, 0
]

func fail(_ reason: String) -> Never {
    FileHandle.standardError.write(Data((reason + "\n").utf8))
    exit(1)
}

guard CommandLine.arguments.count == 2, ["pica", "gx2"].contains(CommandLine.arguments[1])
else { fail("Expected pica or gx2") }

let name = CommandLine.arguments[1]
guard let device = MTLCreateSystemDefaultDevice(), let queue = device.makeCommandQueue()
else { fail("No Metal device or command queue") }

func shader(_ path: String) throws -> MTLFunction {
    let code = try String(contentsOfFile: path, encoding: .utf8)
    let library = try device.makeLibrary(source: code, options: nil)
    guard let entry = library.makeFunction(name: "main0") else { fail("Missing entry in \(path)") }
    return entry
}

func texture(_ w: Int, _ h: Int, _ format: MTLPixelFormat, _ usage: MTLTextureUsage) -> MTLTexture {
    let desc = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: format, width: w, height: h, mipmapped: false)
    desc.usage = usage
    desc.storageMode = format == .depth32Float ? .private : .shared
    guard let image = device.makeTexture(descriptor: desc) else { fail("Texture allocation failed") }
    return image
}

func bindInputs(_ encoder: MTLRenderCommandEncoder) {
    if name == "pica" {
        var attrs = [Float](repeating: 0, count: 3 * 64)
        for i in 0..<3 {
            for j in 0..<8 { attrs[i * 64 + j] = triangle[i * 8 + j] }
        }
        var vs = [Float](repeating: 0, count: 102 * 4)
        var fs = [Float](repeating: 0, count: 9 * 4)
        vs[101 * 4] = 1     // projection.x
        fs[7 * 4] = 127     // alphaRef.x
        encoder.setVertexBytes(attrs, length: attrs.count * 4, index: 0)
        encoder.setVertexBytes(vs, length: vs.count * 4, index: 1)
        encoder.setFragmentBytes(fs, length: fs.count * 4, index: 0)
    } else {
        var fetch = [Int32](repeating: 0, count: 32)
        fetch[0] = 32
        let alpha: [UInt32] = [4, Float(0.5).bitPattern, 0, 0]
        encoder.setVertexBytes(triangle, length: triangle.count * 4, index: 0)
        encoder.setVertexBytes(fetch, length: fetch.count * 4, index: 1)
        encoder.setFragmentBytes(alpha, length: alpha.count * 4, index: 0)
    }
}

func draw() throws -> MTLTexture {
    let desc = MTLRenderPipelineDescriptor()
    desc.vertexFunction = try shader("test.vert.metal")
    desc.fragmentFunction = try shader("test.frag.metal")
    desc.colorAttachments[0].pixelFormat = .rgba8Unorm
    desc.depthAttachmentPixelFormat = .depth32Float
    let pipeline = try device.makeRenderPipelineState(descriptor: desc)
    let tex = texture(2, 2, .rgba8Unorm, .shaderRead)
    tex.replace(region: MTLRegionMake2D(0, 0, 2, 2), mipmapLevel: 0, withBytes: texels, bytesPerRow: 8)
    let target = texture(width, height, .rgba8Unorm, .renderTarget)
    let pass = MTLRenderPassDescriptor()
    pass.colorAttachments[0].texture = target
    pass.colorAttachments[0].loadAction = .clear
    pass.colorAttachments[0].clearColor = MTLClearColorMake(0, 0, 0, 0)
    pass.colorAttachments[0].storeAction = .store
    pass.depthAttachment.texture = texture(width, height, .depth32Float, .renderTarget)
    pass.depthAttachment.loadAction = .clear
    guard let cb = queue.makeCommandBuffer(), let enc = cb.makeRenderCommandEncoder(descriptor: pass),
          let sampler = device.makeSamplerState(descriptor: MTLSamplerDescriptor())
    else { fail("Cannot encode Metal draw") }
    enc.setRenderPipelineState(pipeline)
    enc.setScissorRect(MTLScissorRect(x: 3, y: 5, width: 56, height: 36))
    bindInputs(enc)
    enc.setFragmentTexture(tex, index: 0)
    enc.setFragmentSamplerState(sampler, index: 0)
    enc.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: 3)
    enc.endEncoding()
    cb.commit()
    cb.waitUntilCompleted()
    guard cb.status == .completed else { fail("Metal draw failed: \(String(describing: cb.error))") }
    return target
}

func verify(_ target: MTLTexture) {
    var rgba = [UInt8](repeating: 0, count: width * height * 4)
    target.getBytes(&rgba, bytesPerRow: width * 4, from: MTLRegionMake2D(0, 0, width, height), mipmapLevel: 0)
    var errors = 0
    for y in 0..<height {
        for x in 0..<width {
            let cell = (x >= width / 2 ? 1 : 0) + (y >= height / 2 ? 2 : 0)
            let clear = x < 3 || x >= 59 || y < 5 || y >= 41 || cell == 3
            let index = (y * width + x) * 4
            let expected: [UInt8] = clear ? [0, 0, 0, 0] : Array(texels[cell * 4 ..< cell * 4 + 4])
            let actual = Array(rgba[index ..< index + 4])
            if actual == expected { continue }
            if errors == 0 { print(name, x, y, "expected", expected, "got", actual) }
            errors += 1
        }
    }
    print(device.name, name, width * height - errors, "/", width * height, "RGBA pixels matched")
    if errors != 0 { exit(1) }
}

do { verify(try draw()) }
catch { fail(String(describing: error)) }
