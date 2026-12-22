// SPDX-License-Identifier: AGPL-3.0-only
// Offscreen drawing with local, checked Vivify DepthBlit and "you" GPU programs.
// No game assets or generated shader text are distributed with this test.
import Foundation
import Metal

struct Pair: Decodable {
    let vertex: String
    let fragment: String
    let label: String
}

enum Check: Error {
    case failed(String)
}

guard let device = MTLCreateSystemDefaultDevice(), let queue = device.makeCommandQueue() else {
    throw Check.failed("No Metal device")
}
let edge = 16
let region = MTLRegionMake2D(0, 0, edge, edge)
let triangle: [Float] = [
    -1, -1, 0.5, 1, 0, 0,
     3, -1, 0.5, 1, 2, 0,
    -1,  3, 0.5, 1, 0, 2
]

func texture(_ format: MTLPixelFormat, _ layers: Int, cpu: Bool = false) -> MTLTexture {
    let desc = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: format, width: edge, height: edge, mipmapped: false)
    desc.usage = [.renderTarget, .shaderRead]
    desc.storageMode = cpu ? .shared : .private
    if layers > 1 {
        desc.textureType = .type2DArray
        desc.arrayLength = layers
    }
    return device.makeTexture(descriptor: desc)!
}

func waitForGPU(_ command: MTLCommandBuffer) throws {
    command.commit()
    command.waitUntilCompleted()
    guard command.status == .completed else { throw Check.failed(String(describing: command.error)) }
}

func depthSource(_ format: MTLPixelFormat, _ layers: Int) throws -> MTLTexture {
    let tex = texture(format, layers)
    let command = queue.makeCommandBuffer()!
    for eye in 0..<layers {
        let pass = MTLRenderPassDescriptor()
        let value = eye == 0 ? 0.25 : 0.75
        if format == .depth32Float {
            pass.depthAttachment.texture = tex
            pass.depthAttachment.slice = eye
            pass.depthAttachment.clearDepth = value
            pass.depthAttachment.loadAction = .clear
            pass.depthAttachment.storeAction = .store
        } else {
            pass.colorAttachments[0].texture = tex
            pass.colorAttachments[0].slice = eye
            pass.colorAttachments[0].clearColor = MTLClearColorMake(value, 0, 0, 1)
            pass.colorAttachments[0].loadAction = .clear
            pass.colorAttachments[0].storeAction = .store
        }
        command.makeRenderCommandEncoder(descriptor: pass)!.endEncoding()
    }
    try waitForGPU(command)
    return tex
}

func makeState(_ pair: Pair, _ folder: URL, blades: Bool = false) throws -> MTLRenderPipelineState {
    func function(_ hash: String) throws -> MTLFunction {
        guard hash.count == 64 && hash.allSatisfy({ $0.isHexDigit }) else { throw Check.failed("Invalid key") }
        let source = try String(contentsOf: folder.appendingPathComponent(hash + ".metal"), encoding: .utf8)
        let constants = MTLFunctionConstantValues()
        var mask: UInt32 = 0x76543210
        var baseInstance = true
        constants.setConstantValue(&mask, type: .uint, index: 1)
        constants.setConstantValue(&baseInstance, type: .bool, index: 4)
        return try device.makeLibrary(source: source, options: nil)
            .makeFunction(name: "xlatMtlMain", constantValues: constants)
    }
    let desc = MTLRenderPipelineDescriptor()
    desc.vertexFunction = try function(pair.vertex)
    desc.fragmentFunction = try function(pair.fragment)
    desc.inputPrimitiveTopology = .triangle
    desc.colorAttachments[0].pixelFormat = .rgba16Float
    let layout = MTLVertexDescriptor()
    layout.attributes[0].format = .float4
    layout.attributes[0].bufferIndex = 30
    layout.attributes[1].format = .float2
    layout.attributes[1].bufferIndex = 30
    layout.attributes[1].offset = 16
    layout.layouts[30].stride = 24
    if blades {
        layout.attributes[1].format = .float3
        layout.attributes[2].format = .float4
        layout.attributes[2].bufferIndex = 30
        layout.attributes[2].offset = 28
        layout.layouts[30].stride = 44
    }
    desc.vertexDescriptor = layout
    return try device.makeRenderPipelineState(descriptor: desc)
}

func draw(_ state: MTLRenderPipelineState, _ input: MTLTexture, _ layers: Int, _ globals: [Float],
          second: MTLTexture? = nil, wispRatio: Float? = nil) throws -> MTLTexture {
    let out = texture(.rgba16Float, layers, cpu: true)
    let command = queue.makeCommandBuffer()!
    let pass = MTLRenderPassDescriptor()
    pass.renderTargetArrayLength = layers
    pass.colorAttachments[0].texture = out
    pass.colorAttachments[0].loadAction = .clear
    pass.colorAttachments[0].storeAction = .store
    let enc = command.makeRenderCommandEncoder(descriptor: pass)!
    enc.setRenderPipelineState(state)
    var matrices = [Float](repeating: 0, count: 272)
    for offset in [0, 68, 96, 112] {
        for i in 0..<4 { matrices[offset + i * 5] = 1 }
    }
    triangle.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 30) }
    matrices.withUnsafeBytes {
        enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 0)
        enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 1)
    }
    var camera = [Float](repeating: 0, count: 36)
    if let ratio = wispRatio {
        let projection = layers == 1 ? 20 : 16
        camera[projection] = -1
        camera[projection + 8] = ratio - 1
        camera[projection + 9] = 1
        camera.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 0) }
        matrices.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 2) }
    }
    globals.withUnsafeBytes { enc.setFragmentBytes($0.baseAddress!, length: $0.count, index: 0) }
    camera.withUnsafeBytes {
        enc.setFragmentBytes($0.baseAddress!, length: $0.count, index: 1)
    }
    let sampler = MTLSamplerDescriptor()
    sampler.minFilter = .nearest
    sampler.magFilter = .nearest
    sampler.sAddressMode = .clampToEdge
    sampler.tAddressMode = .clampToEdge
    enc.setFragmentSamplerState(device.makeSamplerState(descriptor: sampler), index: 0)
    enc.setFragmentTexture(input, index: 0)
    if let extra = second {
        enc.setFragmentSamplerState(device.makeSamplerState(descriptor: sampler), index: 1)
        enc.setFragmentTexture(extra, index: 1)
    }
    enc.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: 3, instanceCount: layers)
    enc.endEncoding()
    try waitForGPU(command)
    return out
}

func pixels(_ texture: MTLTexture, _ slice: Int) -> [Float] {
    var values = [Float16](repeating: 0, count: 4 * edge * edge)
    values.withUnsafeMutableBytes {
        texture.getBytes($0.baseAddress!, bytesPerRow: edge * 8, bytesPerImage: edge * edge * 8,
                         from: region, mipmapLevel: 0, slice: slice)
    }
    return values.map(Float.init)
}

func check(_ condition: Bool, _ message: String) throws {
    if !condition { throw Check.failed(message) }
}

// Exercise a previously unsupported grass program with synthetic roots,
// controlled camera distance, green blade colors and separate stereo layers.
func grass(_ file: URL, long: Bool = false) throws {
    let list = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: file))
    var vertices = [Float]()
    for row in 0..<4 {
        for col in 0..<4 {
            let x = Float(col) * 0.45 - 0.7
            let y = Float(row) * 0.45 - 0.85
            for _ in 0..<(long ? 7 : 3) { vertices += [x, y, 0.5, 1, 0, 1, 0, 1, 0, 0, -1] }
        }
    }
    let wind = texture(.rgba16Float, 1, cpu: true)
    [Float16](repeating: 0.6, count: 4 * edge * edge).withUnsafeBytes {
        wind.replace(region: region, mipmapLevel: 0, withBytes: $0.baseAddress!, bytesPerRow: edge * 8)
    }
    for layers in [1, 2] {
        let prefix = (long ? "Bytesized" : "Roystan") + "/Grass s0 p0 v\(layers - 1) "
        guard let pair = list.first(where: { $0.label.hasPrefix(prefix) }) else { throw Check.failed(prefix) }
        let state = try makeState(pair, file.deletingLastPathComponent(), blades: true)
        for (distant, strength) in [(false, Float(0)), (false, Float(0.25)), (true, Float(0.25))] {
            if long && distant { continue }
            var cb = [[Float]](repeating: [Float](repeating: 0, count: 272), count: 4)
            if long {
                cb[0][9] = 20
                cb[0][11] = 0.35
                cb[0][14] = 0.16
                cb[0][15] = 0.02
                cb[0][16] = 1.91
                cb[0][18] = strength
                for index in [29, 31, 33, 35] { cb[0][index] = 1 }
            } else {
                cb[0][12] = 1
                cb[0][13] = 1
                cb[0][18] = strength
                cb[0][20] = 0.35
                cb[0][22] = 0.16
                cb[0][24] = 10
                cb[0][25] = 20
                cb[0][37] = 1
                cb[0][39] = 1
                cb[0][41] = 0.5
                cb[0][43] = 1
            }
            cb[1][18] = distant ? 100 : 0
            cb[3][258] = cb[1][18]
            cb[3][262] = cb[1][18]
            for i in 0..<4 {
                cb[2][i * 5] = 1
                cb[2][16 + i * 5] = 1
                for m in [68, 96, 112] { cb[3][m + i * 5] = 1 }
            }
            let out = texture(.rgba16Float, layers, cpu: true)
            let pass = MTLRenderPassDescriptor()
            pass.renderTargetArrayLength = layers
            pass.colorAttachments[0].texture = out
            pass.colorAttachments[0].loadAction = .clear
            pass.colorAttachments[0].storeAction = .store
            let cmd = queue.makeCommandBuffer()!
            let enc = cmd.makeRenderCommandEncoder(descriptor: pass)!
            enc.setRenderPipelineState(state)
            vertices.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 30) }
            for i in 0..<4 {
                cb[i].withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: i) }
            }
            cb[0].withUnsafeBytes { enc.setFragmentBytes($0.baseAddress!, length: $0.count, index: 0) }
            enc.setVertexSamplerState(device.makeSamplerState(descriptor: MTLSamplerDescriptor()), index: 0)
            enc.setVertexTexture(wind, index: 0)
            if long {
                var indices = [UInt32]()
                for start in stride(from: UInt32(0), to: UInt32(vertices.count / 11), by: 7) {
                    for i in UInt32(0)..<5 {
                        let shift = i & 1
                        indices += [start + i + shift, start + i + 1 - shift, start + i + 2]
                    }
                }
                let indexBuffer = indices.withUnsafeBytes { device.makeBuffer(bytes: $0.baseAddress!, length: $0.count)! }
                enc.drawIndexedPrimitives(type: .triangle, indexCount: indices.count, indexType: .uint32,
                                          indexBuffer: indexBuffer, indexBufferOffset: 0, instanceCount: layers)
            } else {
                enc.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: vertices.count / 11, instanceCount: layers)
            }
            enc.endEncoding()
            try waitForGPU(cmd)
            for eye in 0..<layers {
                let rgba = pixels(out, eye)
                let lit = stride(from: 1, to: rgba.count, by: 4).filter { rgba[$0] >= 0.5 }.count
                let other = stride(from: 0, to: rgba.count, by: 4).filter { rgba[$0] != 0 || rgba[$0 + 2] != 0 }
                try check(other.isEmpty && (distant ? lit == 0 : lit >= 5), "\(prefix) eye \(eye) strength \(strength) distant \(distant) lit \(lit)")
            }
        }
        print(long ? "Verified seven-vertex grass strips, layers" : "Verified grass color and distance culling, layers", layers)
    }
}


// Sample a real depth-dependent effect. At a far/near ratio of 3 the
// 0.25 reversed-Z slice must be visible and the 0.75 slice occluded.
func wisps(_ file: URL) throws {
    let list = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: file))
    var globals = [Float](repeating: 0, count: 20)
    globals[8] = 2
    globals[9] = 10
    globals[12] = 1
    globals[13] = 1
    for layers in [1, 2] {
        let prefix = "You/DropWisp s0 p0 v\(layers - 1) "
        guard let pair = list.first(where: { $0.label.hasPrefix(prefix) }) else { throw Check.failed(prefix) }
        let state = try makeState(pair, file.deletingLastPathComponent())
        for format in [MTLPixelFormat.depth32Float, .r32Float] {
            let input = try depthSource(format, layers)
            for ratio in [Float(3), Float(9)] {
                let output = try draw(state, input, layers, globals, wispRatio: ratio)
                for eye in 0..<layers {
                    let rgba = pixels(output, eye)
                    let visible = ratio == 3 && eye == 0
                    try check(rgba.allSatisfy(\.isFinite) && (visible ? rgba.max()! > 0.2 : rgba.max()! < 0.001),
                              "Depth occlusion failed, ratio \(ratio), eye \(eye), max \(rgba.max()!)")
                }
            }
        }
        print("Verified depth-dependent wisp occlusion, layers", layers)
    }
}

// Exercise the entire bloom program in 42-flux. A constant HDR color
// with alpha 1/4 extracts to 2, adds three scales, then composites at 50%.
func bloom(_ file: URL) throws {
    let pairs = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: file))
    for layers in [1, 2] {
        let base = texture(.rgba16Float, layers, cpu: true)
        for eye in 0..<layers {
            var values = [Float16](repeating: 0, count: edge * edge * 4)
            for pixel in stride(from: 0, to: values.count, by: 4) {
                values[pixel + eye] = 8
                values[pixel + 3] = 0.25
            }
            values.withUnsafeBytes {
                base.replace(region: region, mipmapLevel: 0, slice: eye, withBytes: $0.baseAddress!,
                             bytesPerRow: edge * 8, bytesPerImage: edge * edge * 8)
            }
        }
        var image = base, down = base
        for pass in 0...5 {
            let prefix = "PostProcessing/Bloom s0 p\(pass) v\(layers == 2 ? 2 : 0) "
            guard let pair = pairs.first(where: { $0.label.hasPrefix(prefix) }) else { throw Check.failed(prefix) }
            let state = try makeState(pair, file.deletingLastPathComponent())
            var constants = [Float](repeating: 0, count: 20)
            constants[8] = 1 / Float(edge)
            constants[9] = 1 / Float(edge)
            constants[12] = 0.5
            constants[16] = 1 / Float(edge)
            constants[17] = 1 / Float(edge)
            let first = pass == 5 ? base : pass >= 2 ? down : image
            image = try draw(state, first, layers, constants, second: pass >= 2 ? image : nil)
            if pass == 1 { down = image }
            let expected: Float = [2, 2, 4, 6, 8, 12][pass]
            for eye in 0..<layers {
                let rgba = pixels(image, eye)
                try check(rgba.indices.allSatisfy { abs(rgba[$0] - ($0 % 4 == eye ? expected : 0)) < 0.005 },
                          "\(prefix) eye \(eye) expected \(expected) saw \(rgba.prefix(4))")
            }
        }
        print("Verified six-pass HDR bloom, layers", layers)
    }
}

func run() throws {
    let args = CommandLine.arguments
    guard (3...6).contains(args.count) else { throw Check.failed("Expected depth and map pipeline manifests") }
    if args.count >= 4 { try grass(URL(fileURLWithPath: args[3])) }
    if args.count >= 5 { try bloom(URL(fileURLWithPath: args[4])) }
    if args.count >= 6 { try grass(URL(fileURLWithPath: args[5]), long: true) }
    try wisps(URL(fileURLWithPath: args[2]))
    let depth = URL(fileURLWithPath: args[1])
    let song = URL(fileURLWithPath: args[2])
    let depthPairs = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: depth))
    let songPairs = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: song))
    for mode in ["DepthBlit", "DepthBlitArraySlice"] {
        for stereo in [false, true] {
            if stereo && mode == "DepthBlitArraySlice" { continue } // Vivify extracts one slice per draw.
            let prefix = "VivifyInternal/\(mode) s0 p0 v\(stereo ? 1 : 0) "
            guard let pair = depthPairs.first(where: { $0.label.hasPrefix(prefix) }) else { throw Check.failed(prefix) }
            let state = try makeState(pair, depth.deletingLastPathComponent())
            let explicitSlice = mode == "DepthBlitArraySlice"
            let layers = stereo || explicitSlice ? 2 : 1
            for format in [MTLPixelFormat.r32Float, .depth32Float] {
                let input = try depthSource(format, layers)
                for slice in 0..<(explicitSlice ? 2 : 1) {
                    var values = [Float](repeating: 0, count: 20)
                    values[8] = Float(slice)
                    let out = try draw(state, input, stereo ? 2 : 1, values)
                    for eye in 0..<out.arrayLength {
                        let expected: Float = slice + eye == 0 ? 0.25 : 0.75
                        let rgba = pixels(out, eye)
                        try check(stride(from: 0, to: rgba.count, by: 4).allSatisfy { abs(rgba[$0] - expected) < 0.001 },
                                  "\(prefix) eye \(eye) slice \(slice) expected \(expected) saw \(rgba[0])")
                    }
                }
                print("Verified", prefix, format == .r32Float ? "R32" : "native depth", "layers", layers)
            }
        }
    }
    for layers in [1, 2] {
        var image = texture(.rgba16Float, layers, cpu: true)
        let center = edge / 2
        for eye in 0..<layers {
            var values = [Float16](repeating: 0, count: edge * edge * 4)
            values[(center * edge + center) * 4 + eye] = 18
            values.withUnsafeBytes {
                image.replace(region: region, mipmapLevel: 0, slice: eye, withBytes: $0.baseAddress!,
                              bytesPerRow: edge * 8, bytesPerImage: edge * edge * 8)
            }
        }
        for pass in 0...1 {
            let prefix = "You/DropEffects s0 p\(pass) v\(layers - 1) "
            guard let pair = songPairs.first(where: { $0.label.hasPrefix(prefix) }) else { throw Check.failed(prefix) }
            let state = try makeState(pair, song.deletingLastPathComponent())
            var constants = [Float](repeating: 0, count: 20)
            constants[pass == 0 ? 8 : 15] = Float(bitPattern: 1)
            constants[pass == 0 ? 9 : 16] = 0.25
            constants[pass == 0 ? 10 : 13] = 1
            image = try draw(state, image, layers, constants)
            for eye in 0..<layers {
                let rgba = pixels(image, eye)
                let channel = stride(from: eye, to: rgba.count, by: 4).map { rgba[$0] }
                let leakage = stride(from: 1 - eye, to: rgba.count, by: 4).map { abs(rgba[$0]) }
                let lit = channel.filter { $0 > 0.01 }.count
                let energy = channel.reduce(0, +)
                try check(channel.allSatisfy(\.isFinite) && leakage.allSatisfy { $0 < 0.001 } &&
                          abs(energy - 18) < 0.05 && lit == (pass == 0 ? 3 : 9) && (channel.max() ?? 0) > 1,
                          "\(prefix) eye \(eye) lit \(lit) sum \(energy) max \(channel.max() ?? 0)")
            }
        }
        print("Verified two-pass HDR blur and eye isolation, layers", layers)
    }
}

do {
    print("Offscreen Metal", device.name)
    try run()
} catch {
    print("FAILED", error)
    exit(1)
}
