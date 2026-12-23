// SPDX-License-Identifier: AGPL-3.0-only
// Offscreen drawing with local, checked Vivify and map GPU programs.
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

func depthSource(_ format: MTLPixelFormat, _ layers: Int, clear: Double? = nil) throws -> MTLTexture {
    let tex = texture(format, layers)
    let command = queue.makeCommandBuffer()!
    for eye in 0..<layers {
        let pass = MTLRenderPassDescriptor()
        let value = clear ?? (eye == 0 ? 0.25 : 0.75)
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

func makeState(_ pair: Pair, _ folder: URL, blades: Bool = false, packed: Bool = false,
               overlay: Bool = false) throws -> MTLRenderPipelineState {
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
    if overlay {
        let color = desc.colorAttachments[0]!
        color.isBlendingEnabled = true
        color.sourceRGBBlendFactor = .one
        color.destinationRGBBlendFactor = .oneMinusSourceAlpha
        color.sourceAlphaBlendFactor = .one
        color.destinationAlphaBlendFactor = .oneMinusSourceAlpha
    }
    let layout = MTLVertexDescriptor()
    layout.attributes[0].format = .float4
    layout.attributes[0].bufferIndex = 30
    layout.attributes[1].format = .float2
    layout.attributes[1].bufferIndex = 30
    layout.attributes[1].offset = 16
    layout.layouts[30].stride = 24
    if blades || packed {
        layout.attributes[1].format = .float3
        layout.attributes[2].format = .float4
        layout.attributes[2].bufferIndex = 30
        layout.attributes[2].offset = 28
        layout.attributes[3].format = .float2
        layout.attributes[3].bufferIndex = 30
        layout.attributes[3].offset = 44
        layout.layouts[30].stride = 52
    }
    if blades && pair.label.hasPrefix("Roystan/") {
        layout.attributes[4].format = .float4
        layout.attributes[4].bufferIndex = 30
        layout.attributes[4].offset = 52
        layout.layouts[30].stride = 68
    }
    if packed {
        for i in 4..<10 {
            layout.attributes[i].format = .float4
            layout.attributes[i].bufferIndex = 30
            layout.attributes[i].offset = 52 + 16 * (i - 4)
        }
        layout.layouts[30].stride = 148
    }
    desc.vertexDescriptor = layout
    return try device.makeRenderPipelineState(descriptor: desc)
}

func draw(_ state: MTLRenderPipelineState, _ input: MTLTexture, _ layers: Int, _ globals: [Float],
          second: MTLTexture? = nil, wispRatio: Float? = nil, time: Float = 0,
          filter: MTLSamplerMinMagFilter = .nearest, distance: Float? = nil, over: MTLTexture? = nil, flare: Bool = false) throws -> MTLTexture {
    let out = over ?? texture(.rgba16Float, layers, cpu: true)
    let command = queue.makeCommandBuffer()!
    let pass = MTLRenderPassDescriptor()
    pass.renderTargetArrayLength = layers
    pass.colorAttachments[0].texture = out
    pass.colorAttachments[0].loadAction = over == nil ? .clear : .load
    if distance != nil { pass.colorAttachments[0].clearColor = MTLClearColorMake(1, 1, 1, 1) }
    pass.colorAttachments[0].storeAction = .store
    let enc = command.makeRenderCommandEncoder(descriptor: pass)!
    enc.setRenderPipelineState(state)
    var matrices = [Float](repeating: 0, count: 272)
    for offset in [0, 68, 96, 112] {
        for i in 0..<4 { matrices[offset + i * 5] = 1 }
    }
    var points = triangle
    if let z = distance {
        // Use finite reversed-Z projection and a screen-filling slice of the sphere.
        let far: Float = 600, near: Float = 0.05
        for offset in [68, 96, 112] {
            matrices[offset + 10] = -near / (far - near)
            matrices[offset + 11] = 1
            matrices[offset + 14] = near * far / (far - near)
            matrices[offset + 15] = 0
        }
        for i in stride(from: 0, to: points.count, by: 6) {
            points[i] *= z
            points[i + 1] *= z
            points[i + 2] = z
        }
    }
    points.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 30) }
    matrices.withUnsafeBytes {
        enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 0)
        enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 1)
    }
    var camera = [Float](repeating: 0, count: 36)
    camera[1] = time
    if flare {
        let projection = layers == 1 ? 20 : 16
        camera[projection] = -1
        camera[projection + 8] = 11999
        camera[projection + 9] = 1
        camera.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 0) }
        matrices.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 2) }
    }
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
    sampler.minFilter = filter
    sampler.magFilter = filter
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
            let width = long ? 7 : 3
            for i in 0..<width {
                vertices += [x, y, 0.5, 1, 0, 1, 0, 1, 0, 0, -1, -Float(width), Float(long ? i : (i + 1) % 3)]
                if !long { vertices += [0.35, 0, 0.16, 0] }
            }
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
        for (distant, prepared, strength) in [(false, true, Float(0)), (false, true, 0.25),
                                               (true, true, 0.25), (false, false, 0.25)] {
            if long && distant { continue }
            var input = vertices
            if !prepared {
                for i in stride(from: 11, to: input.count, by: long ? 13 : 17) {
                    input[i] = 0.5
                    input[i + 1] = 0.5
                }
            }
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
                // The prepared dimensions must win over a mismatched culling register.
                cb[0][23] = 75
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
            pass.colorAttachments[0].clearColor = MTLClearColorMake(0, 0, 0, 0)
            pass.colorAttachments[0].storeAction = .store
            let cmd = queue.makeCommandBuffer()!
            let enc = cmd.makeRenderCommandEncoder(descriptor: pass)!
            enc.setRenderPipelineState(state)
            let vb = input.withUnsafeBytes { device.makeBuffer(bytes: $0.baseAddress!, length: $0.count)! }
            enc.setVertexBuffer(vb, offset: 0, index: 30)
            for i in 0..<4 {
                cb[i].withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: i) }
            }
            cb[0].withUnsafeBytes { enc.setFragmentBytes($0.baseAddress!, length: $0.count, index: 0) }
            enc.setVertexSamplerState(device.makeSamplerState(descriptor: MTLSamplerDescriptor()), index: 0)
            enc.setVertexTexture(wind, index: 0)
            if long {
                var indices = [UInt32]()
                for start in stride(from: UInt32(0), to: UInt32(vertices.count / 13), by: 7) {
                    for i in UInt32(0)..<5 {
                        let shift = i & 1
                        indices += [start + i + shift, start + i + 1 - shift, start + i + 2]
                    }
                }
                let indexBuffer = indices.withUnsafeBytes { device.makeBuffer(bytes: $0.baseAddress!, length: $0.count)! }
                enc.drawIndexedPrimitives(type: .triangle, indexCount: indices.count, indexType: .uint32,
                                          indexBuffer: indexBuffer, indexBufferOffset: 0, instanceCount: layers)
            } else {
                enc.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: vertices.count / 17, instanceCount: layers)
            }
            enc.endEncoding()
            try waitForGPU(cmd)
            for eye in 0..<layers {
                let rgba = pixels(out, eye)
                let lit = stride(from: 1, to: rgba.count, by: 4).filter { rgba[$0] >= 0.5 }.count
                let other = stride(from: 0, to: rgba.count, by: 4).filter { rgba[$0] != 0 || rgba[$0 + 2] != 0 }
                try check(other.isEmpty && (distant || !prepared ? rgba.allSatisfy { $0 == 0 } : lit >= 5), "\(prefix) eye \(eye) strength \(strength) distant \(distant) lit \(lit)")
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

// Use the original converted programs with synthetic packed triangle inputs.
// Each extra corner takes three UV channels in GeometryPreparation.Surface.
func drawExpanded(_ file: URL, _ name: String, width: Int, passIndex: Int, base: Int,
                  layers: Int, active: Bool) throws -> [Float] {
    let vertex = base + (layers == 2 ? (width == 12 ? 2 : 1) : 0)
    let list = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: file))
    let prefix = "\(name) s0 p\(passIndex) v\(vertex) "
    guard let pair = list.first(where: { $0.label.hasPrefix(prefix) }) else { throw Check.failed(prefix) }
    let light = width == 8
    let particle = width == 4
    let state = try makeState(pair, file.deletingLastPathComponent(), packed: !particle)
    let corners: [[Float]] = [
        [-0.75, -0.75, 0.5, 0, 0],
        [0.75, -0.75, 0.5, 1, 0],
        [-0.75, 0.75, 0.5, 0, 1]
    ]
    var vertices = [Float]()
    for i in 0..<width {
        let start = light ? [0, 1, 2, 1, 0, 0, 0, 0][i] : 0
        for offset in 0..<3 {
            let c = corners[(start + offset) % 3]
            vertices += [c[0], c[1], c[2]]
            if offset == 0 { vertices.append(1) }
            vertices += [0, 0, 1, 1, 0, 0, -1, c[3], c[4]]
        }
    }
    var idx: [UInt32] = width == 12 ? Array(0..<12) : [0, 1, 2, 2, 1, 3]
    if light { idx += [4, 5, 6, 6, 5, 7] }
    // Center sample of the visualizer's 854 x 480 input grid. Use the actual
    // vertex ID because the converted stage recovers the primitive from it.
    let pos = particle ? 4 * (240 * 854 + 427) : 0
    idx = idx.map { $0 + UInt32(pos) }
    let ib = device.makeBuffer(bytes: idx, length: idx.count * 4)!
    let vb = particle ? device.makeBuffer(length: (pos + 4) * 24)! :
        device.makeBuffer(bytes: vertices, length: vertices.count * 4)!
    var camera = [Float](repeating: 0, count: 36)
    camera[0] = 0.05; camera[1] = 1; camera[18] = -3
    // UnityPerCamera omits the position float4 when UnityStereoGlobals is bound.
    let shift = layers == 2 ? 4 : 0
    camera[20 - shift] = 1
    camera[24 - shift] = Float(edge); camera[25 - shift] = Float(edge)
    var world = [Float](repeating: 0, count: 48)
    var frame = [Float](repeating: 0, count: 272)
    for i in 0..<4 {
        world[i * 5] = 1; world[16 + i * 5] = 1
        frame[36 + i * 5] = 1; frame[68 + i * 5] = 1
    }
    if layers == 2 {
        frame = .init(repeating: 0, count: 272)
        for offset in [32, 48, 96, 112] {
            for i in 0..<4 { frame[offset + i * 5] = 1 }
        }
        frame[258] = -3; frame[262] = -3
    }
    var globals = [Float](repeating: 0, count: 80)
    var props = [Float](repeating: 0, count: 12)
    props[0] = 0.25; props[1] = 2; props[2] = 0.5
    globals[16] = 1; globals[17] = 1; globals[75] = 0.75
    if particle {
        globals[8...15] = [1/854, 1/480, 854, 480, 1, 1, 0, 0]
        globals[20] = 1; globals[21] = 1
        globals[24...29] = [1, 1, 1, 1, 2, 0.3]
        globals[36] = 0.75
        world[14] = 0.5
        // Oblique view makes the audio-driven Z displacement measurable in pixels.
        for start in (layers == 2 ? [96, 112] : [68]) {
            frame[start + 8] = 1; frame[start + 12] = -0.5
            frame[start + 10] = 0.5; frame[start + 14] = 0.25
        }
        globals[31] = 20
        globals[33] = 1
    }
    if light {
        camera[35 - shift] = active ? 1 : 0
        globals[52] = 1; globals[53] = 1
    }
    if width == 12 {
        globals[59] = 1; globals[60] = 0.125
        if !active {
            // The cut-plane flag is an integer in the packed constants.
            globals[74] = Float(bitPattern: 1)
            props[10] = -1
        }
    }
    let out = texture(.rgba16Float, layers, cpu: true)
    let command = queue.makeCommandBuffer()!
    let pass = MTLRenderPassDescriptor()
    pass.renderTargetArrayLength = layers
    pass.colorAttachments[0].texture = out
    pass.colorAttachments[0].clearColor = MTLClearColorMake(0, 0, 0, 0)
    pass.colorAttachments[0].loadAction = .clear
    pass.colorAttachments[0].storeAction = .store
    let enc = command.makeRenderCommandEncoder(descriptor: pass)!
    enc.setRenderPipelineState(state)
    enc.setVertexBuffer(vb, offset: 0, index: 30)
    let empty = [Float](repeating: 0, count: 128)
    let extra: [[Float]] = light ? [world, props] : particle ? [world, frame] :
        passIndex == 1 ? [world, frame, props] : [empty, empty, world, frame, props]
    for (i, data) in ([globals, camera] + extra).enumerated() {
        data.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: i) }
    }
    let fs = (light ? [] : [globals, particle || passIndex == 1 ? camera : props])
    for (i, data) in fs.enumerated() {
        data.withUnsafeBytes { enc.setFragmentBytes($0.baseAddress!, length: $0.count, index: i) }
    }
    if particle {
        let sampler = device.makeSamplerState(descriptor: MTLSamplerDescriptor())!
        for i in 0..<3 {
            let tex = texture(.rgba16Float, 1, cpu: true)
            let color: [Float16] = i == 0 ? [0.25, 1, 0.5, 1] : i == 1 ? [1, 1, 1, 1] : [0, 0, 0, 0]
            Array(repeating: color, count: edge * edge).flatMap { $0 }.withUnsafeBytes {
                tex.replace(region: region, mipmapLevel: 0, withBytes: $0.baseAddress!, bytesPerRow: edge * 8)
            }
            if i == 0 { enc.setVertexTexture(tex, index: i) }
            enc.setFragmentTexture(tex, index: i)
            enc.setFragmentSamplerState(sampler, index: i)
        }
        let desc = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .rgba32Float, width: 128, height: 64, mipmapped: false)
        desc.storageMode = .shared
        let audio = device.makeTexture(descriptor: desc)!
        let sound = [Float](repeating: active ? 1 : 0, count: 128 * 64 * 4)
        sound.withUnsafeBytes {
            audio.replace(region: MTLRegionMake2D(0, 0, 128, 64), mipmapLevel: 0, withBytes: $0.baseAddress!, bytesPerRow: 128 * 16)
        }
        enc.setVertexTexture(audio, index: 1)
        enc.setVertexSamplerState(sampler, index: 0)
    }
    enc.drawIndexedPrimitives(type: .triangle, indexCount: idx.count, indexType: .uint32,
                              indexBuffer: ib, indexBufferOffset: 0, instanceCount: layers)
    enc.endEncoding()
    try waitForGPU(command)
    var centers = [Float]()
    for layer in 0..<layers {
        let samples = pixels(out, layer)
        try check(samples.allSatisfy(\.isFinite), "\(name) produced a non-finite pixel")
        let indices = stride(from: 0, to: samples.count, by: 4).filter { i in
            samples[i..<(i + 4)].contains { $0 != 0 }
        }
        if !particle && !active {
            try check(indices.isEmpty, "\(name) ignored the projection or cut plane")
            continue
        }
        try check(!indices.isEmpty && indices.count < edge * edge, "\(name) invalid coverage on layer \(layer)")
        if light {
            // Light data is encoded into a texture. Check all three corner
            // positions and the HDR color, rather than expecting lit pixels.
            for expected: [Float] in [[-0.75, -0.75, 0.5], [0.75, -0.75, 0.5],
                                       [-0.75, 0.75, 0.5], [0.25, 2, 0.5]] {
                try check(indices.contains { samples[$0..<($0 + 3)].elementsEqual(expected) }, "Missing light data")
            }
        } else if particle {
            try check(indices.allSatisfy { samples[$0..<($0 + 3)].elementsEqual([0.5, 2, 1]) },
                      "Particle color or texture changed")
            let x = indices.reduce(0) { $0 + (($1 / 4) % edge) }
            centers.append(Float(x) / Float(indices.count))
        } else if passIndex == 0 {
            try check(indices.allSatisfy { samples[$0..<($0 + 4)].elementsEqual([0.25, 2, 0.5, 0.75]) },
                      "\(name) changed the outline color or bloom")
        } else {
            try check(indices.contains { samples[$0] > 0.01 }, "Empty wireframe")
        }
    }
    return centers
}

func testExpanded(_ dissolve: URL, _ screen: URL) throws {
    for layers in [1, 2] {
        func exercise(_ file: URL, _ name: String, _ width: Int, pass: Int = 0, base: Int = 0) throws {
            let on = try drawExpanded(file, name, width: width, passIndex: pass, base: base, layers: layers, active: true)
            let off = try drawExpanded(file, name, width: width, passIndex: pass, base: base, layers: layers, active: false)
            if width == 4 {
                try check(on.count == layers && off.count == layers &&
                          zip(off, on).allSatisfy { abs($0 - $1) > 1 },
                          "Particle did not move with the audio texture")
            }
            print("Verified \(name) pass \(pass) with two input states, layers \(layers)")
        }
        try exercise(dissolve, "Vilar/GeometryDissolve", 12)
        try exercise(dissolve, "Vilar/GeometryDissolveOutline", 12)
        try exercise(dissolve, "Vilar/GeometryDissolve", 12, pass: 1, base: 14)
        try exercise(screen, "AreaLit/LightMesh", 8)
        try exercise(screen, "AshleyScarlet/ParticleScreen/Visualizer", 4)
    }
}

// Feed synthetic, non-degenerate directions to the map fragment programs.
// The draw covers both sides of a two-sided note and both eyes, independent
// of FPFC camera pose and available meshes.
func shade(_ file: URL, name: String, variant: Int, fields: String, setup: String,
           inputs: [[Float]], lit: Bool = false) throws -> [[Float]] {
    let list = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: file))
    guard let pair = list.first(where: { $0.label.hasPrefix(name + " ") && $0.label.hasSuffix(" f\(variant)") }),
          pair.fragment.count == 64, pair.fragment.allSatisfy({ $0.isHexDigit }) else { throw Check.failed(name) }
    let source = try String(contentsOf: file.deletingLastPathComponent().appendingPathComponent(pair.fragment + ".metal"), encoding: .utf8)
    let vertex = """
    #include <metal_stdlib>
    using namespace metal;
    struct V { float4 pos [[position]]; uint layer [[render_target_array_index]]; \(fields) };
    vertex V probe(uint id [[vertex_id]], uint eye [[instance_id]]) {
        V v;
        float2 uv = float2(id == 1 ? 2 : 0, id == 2 ? 2 : 0);
        v.pos = float4(uv * 2 - 1, 0.5f, 1.0f);
        v.layer = eye;
        \(setup)
        return v;
    }
    """
    let constants = MTLFunctionConstantValues()
    var mask: UInt32 = 0x76543210
    constants.setConstantValue(&mask, type: .uint, index: 1)
    let d = MTLRenderPipelineDescriptor()
    d.vertexFunction = try device.makeLibrary(source:vertex,options:nil).makeFunction(name:"probe")
    d.fragmentFunction = try device.makeLibrary(source:source,options:nil).makeFunction(name:"xlatMtlMain",constantValues:constants)
    d.colorAttachments[0].pixelFormat = .rgba16Float
    d.inputPrimitiveTopology = .triangle
    let state = try device.makeRenderPipelineState(descriptor:d)
    let layers = variant % 2 + 1
    let output = texture(.rgba16Float, layers, cpu:true)
    let pass = MTLRenderPassDescriptor()
    pass.renderTargetArrayLength = layers
    pass.colorAttachments[0].texture = output
    pass.colorAttachments[0].loadAction = .clear
    pass.colorAttachments[0].storeAction = .store
    let cmd = queue.makeCommandBuffer()!
    let enc = cmd.makeRenderCommandEncoder(descriptor:pass)!
    enc.setRenderPipelineState(state)
    for (i, values) in inputs.enumerated() {
        var padded = values
        padded += [Float](repeating:0,count:320-padded.count)
        padded.withUnsafeBytes { enc.setFragmentBytes($0.baseAddress!,length:$0.count,index:i) }
    }
    if lit {
        let cube = MTLTextureDescriptor.textureCubeDescriptor(pixelFormat:.rgba8Unorm, size:1, mipmapped:false)
        cube.storageMode = .shared
        let image = device.makeTexture(descriptor:cube)!
        for i in 0..<6 {
            var grey: UInt32 = 0xff808080
            image.replace(region:MTLRegionMake2D(0,0,1,1), mipmapLevel:0, slice:i, withBytes:&grey,bytesPerRow:4,bytesPerImage:4)
        }
        enc.setFragmentTexture(image,index:0)
        enc.setFragmentSamplerState(device.makeSamplerState(descriptor:MTLSamplerDescriptor()), index:0)
    }
    enc.drawPrimitives(type:.triangle, vertexStart:0, vertexCount:3,instanceCount:layers)
    enc.endEncoding()
    try waitForGPU(cmd)
    return (0..<layers).map { pixels(output,$0) }
}

// Read back positions immediately before rasterization. A clipped triangle
// can look like a passing black image even if the vertex positions were NaN.
func checkInflection(_ file: URL, layers: Int) throws {
    let list = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: file))
    let label = "You/EndingVeins s0 p0 v\(layers - 1) "
    guard let pair = list.first(where: { $0.label.hasPrefix(label) }),
          pair.vertex.count == 64, pair.vertex.allSatisfy({ $0.isHexDigit }) else { throw Check.failed(label) }
    let fileURL = file.deletingLastPathComponent().appendingPathComponent(pair.vertex + ".metal")
    let slice = layers == 2 ? "uint(output.mtl_Layer)" : "0u"
    let source = try String(contentsOf: fileURL, encoding: .utf8)
        .replacingOccurrences(of: "vertex Mtl_VertexOut xlatMtlMain(", with:
            "vertex Mtl_VertexOut xlatMtlMain(uint vid [[vertex_id]], device float4* captured [[buffer(27)]], ")
        .replacingOccurrences(of: "return output;", with:
            "captured[3u * \(slice) + vid] = output.mtl_Position; return output;")
    let d = MTLRenderPipelineDescriptor()
    var enabled = true
    let constants = MTLFunctionConstantValues()
    constants.setConstantValue(&enabled, type: .bool, index: 4)
    d.vertexFunction = try device.makeLibrary(source: source, options: nil)
        .makeFunction(name: "xlatMtlMain", constantValues: constants)
    d.colorAttachments[0].pixelFormat = .rgba16Float
    d.fragmentFunction = try device.makeLibrary(source: """
        #include <metal_stdlib>
        using namespace metal;
        fragment float4 plain() { return float4(1.0); }
        """, options: nil).makeFunction(name: "plain")
    d.inputPrimitiveTopology = .triangle
    let layout = MTLVertexDescriptor()
    layout.attributes[0].format = .float4
    layout.attributes[0].bufferIndex = 30
    layout.attributes[1].format = .float2
    layout.attributes[1].bufferIndex = 30
    layout.attributes[1].offset = 16
    layout.layouts[30].stride = 24
    d.vertexDescriptor = layout
    let state = try device.makeRenderPipelineState(descriptor: d)
    let pass = MTLRenderPassDescriptor()
    pass.colorAttachments[0].texture = texture(.rgba16Float, layers)
    pass.colorAttachments[0].loadAction = .clear
    pass.colorAttachments[0].storeAction = .dontCare
    pass.renderTargetArrayLength = layers
    let cmd = queue.makeCommandBuffer()!
    let enc = cmd.makeRenderCommandEncoder(descriptor: pass)!
    enc.setRenderPipelineState(state)
    let vertices: [Float] = [1, -220, 4, 1, 0, 0, 1, -101, 2, 1, 1, 0, 2, 25, 1, 1, 0, 1]
    var cb = [[Float]](repeating: [Float](repeating: 0, count: 272), count: 4)
    cb[0][9] = 479
    cb[0][11] = -100
    cb[0][12] = -357
    cb[0][13] = 9
    cb[1][1] = 110
    for j in 0..<4 {
        for offset in [0, 16] { cb[2][offset + 5*j] = 1 }
        for offset in [68, 96, 112] { cb[3][offset + 5*j] = 1 }
    }
    let capture = device.makeBuffer(length: layers * 48, options: .storageModeShared)!
    memset(capture.contents(), 0, capture.length)
    enc.setVertexBuffer(capture, offset: 0, index: 27)
    for (i, data) in cb.enumerated() {
        data.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: i) }
    }
    vertices.withUnsafeBytes { enc.setVertexBytes($0.baseAddress!, length: $0.count, index: 30) }
    enc.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: 3, instanceCount: layers)
    enc.endEncoding()
    try waitForGPU(cmd)
    let result = Array(UnsafeBufferPointer(start: capture.contents().assumingMemoryBound(to: Float.self), count: 12 * layers))
    for i in stride(from: 0, to: result.count, by: 4) {
        try check(result[i..<(i+4)].allSatisfy(\.isFinite) && abs(result[i+3] - 1) < 0.001,
                  "\(label) invalid position at \(i / 4)")
    }
    print("Verified ending scene positions across the inflection point, layers", layers)
}

// Render the original layers in order. White clear makes a clipped shell
// visible even when the subsequent additive materials are individually valid.
func checkSky(_ file: URL, layers: Int, background: [Float], flower: [Float]) throws {
    let list = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: file))
    func state(_ name: String, pass: Int = 0, depth: Bool = false, overlay: Bool = false) throws -> MTLRenderPipelineState {
        let prefix = "You/\(name) s0 p\(pass) v\(layers - 1 + (depth ? 2 : 0)) "
        guard let pair = list.first(where: { $0.label.hasPrefix(prefix) }) else { throw Check.failed(prefix) }
        return try makeState(pair, file.deletingLastPathComponent(), overlay: overlay)
    }
    let base = try state("SimpleColor")
    let depth = try depthSource(.r32Float, layers, clear: 0)
    let pad = [Float](repeating: 0, count: 8)
    func dark() throws -> MTLTexture {
        let target = try draw(base, depth, layers, background, distance: 4576.4)
        for eye in 0..<layers {
            try check(pixels(target, eye).allSatisfy { $0 == 0 }, "Black shell clipped or leaking glow in eye \(eye)")
        }
        return target
    }
    let prop = try draw(base, depth, layers, flower, distance: 300)
    for eye in 0..<layers {
        let rgba = pixels(prop, eye)
        try check(rgba[0] == 0 && (0.59...0.63).contains(rgba[1]) && rgba[2] == 1 && rgba[3] == 1,
                  "Lost flower color or glow")
    }
    func inspect(_ image: MTLTexture, _ label: String, minimum: Int) throws {
        for eye in 0..<layers {
            let rgba = pixels(image, eye)
            var colored = 0, white = 0
            for i in stride(from: 0, to: rgba.count, by: 4) {
                let rgb = rgba[i..<(i + 3)]
                if rgb.max()! - rgb.min()! > 0.001 { colored += 1 }
                if rgb.min()! > 0.95 { white += 1 }
            }
            try check(rgba.allSatisfy(\.isFinite) && colored >= minimum && white < edge * edge / 8,
                      "\(label) eye \(eye), \(colored) colored and \(white) white pixels")
        }
    }
    let flare = try state("AmbientFlare", depth: true, overlay: true)
    let edgePass = try state("EdgeHighlights")
    for (name, time, params) in [("BuildupPanel", Float(86.1), [Float(24),0.52,180]),
                                 ("VeinBacklight", 95, [0.9])] {
        let panel = try state(name, overlay: true)
        let layer = try draw(panel, depth, layers, pad + params, time: time, over: dark())
        try inspect(layer, name, minimum: 1)
        let light: [Float] = [38.94,0.72,time == 95 ? -16 : -4.4,0.18,1,
                              time == 95 ? 0 : -0.5,time == 95 ? 0.2 : 0.8,1,0.298,0]
        let lit = try draw(flare, depth, layers, pad + light, time: time, over: layer, flare: true)
        let frame = try draw(edgePass, lit, layers, pad + [0.138,1.59,0.058,0])
        try inspect(frame, name + " with flare and blur", minimum: 4)
    }
    print("Verified dark shell, flower color, buildup and vine lighting, layers", layers)
    let rings = try state("DropSkybox", overlay: true)
    let horizontal = try state("DropEffects")
    let vertical = try state("DropEffects", pass: 1)
    func render(_ mirrors: Float, steps: Float) throws -> [[Float]] {
        let sky = try draw(rings, depth, layers, pad + [6.05,479.2,0.6,1,0.589,1,0.323,mirrors,0.3],
                           time: 98, distance: 890.35, over: dark())
        let wide = try draw(horizontal, sky, layers, pad + [steps,0.109,1,0.758], time: 98, filter: .linear)
        let image = try draw(vertical, wide, layers, pad + [1,0.0046,1.18,0.81,0.43,1,0.758,steps,0.109],
                             time: 98, filter: .linear)
        try inspect(image, "Ring blur", minimum: edge * edge / 4)
        return (0..<layers).map { pixels(image, $0) }
    }
    let reference = try render(Float(bitPattern: 5), steps: Float(bitPattern: 3))
    let floats = try render(5, steps: 3)
    let changed = try render(7, steps: 3)
    let centered = try render(5, steps: 0)
    try check(floats == reference && changed != reference && centered != reference,
              "Ring count or blur no longer follows the chart")
    print("Verified colored rings through both blur passes, integer and float uploads, layers", layers)
}

func checkMountain(_ file: URL, variant: Int, globals: [Float]) throws {
    func sample(_ z: Int, _ time: Float) throws -> [[Float]] {
        try shade(file, name: "You/EndingMountains", variant: variant,
                  fields: "float3 n [[user(TEXCOORD0)]]; float4 p [[user(TEXCOORD1)]];",
                  setup: "v.n = normalize(float3(0,-0.5,1)); v.p = float4((uv-0.5f)*100.0f,\(z),1);",
                  inputs: [globals, [0,time], [0]])
    }
    // Hold chart state and camera fixed while Unity time crosses both signs
    // of the light's sine wave twice. Only surfaces within reach can pulse.
    let near = try sample(5, 0)
    for step in 0..<32 {
        let slices = try sample(5, .pi * (Float(step) + 0.5) / 8)
        for (i, values) in slices.enumerated() {
            try check(values.allSatisfy { $0.isFinite && $0 >= 0 && $0 < 0.01 } && values.contains { $0 > 0.001 },
                      "Mountain foreground is missing or overexposed")
            try check(values == near[i], "Foreground changed with the song held still")
        }
    }
    let low = try sample(355, 1.5 * .pi)
    let high = try sample(355, 0.5 * .pi)
    for (a, b) in zip(low, high) {
        try check((a + b).allSatisfy { $0.isFinite && $0 >= 0 && $0 < 0.25 } &&
                  zip(a, b).contains { $1 - $0 > 0.001 }, "Missing or clipped local light")
    }
    print("Verified steady mountain foreground and animated local light, layers", near.count)
}

func checkColors(_ song: URL, notes: URL) throws {
    let path = song.deletingLastPathComponent().appendingPathComponent("materials.json")
    let materials = try JSONDecoder().decode([String: [Float]].self, from: Data(contentsOf: path))
    let offsets = [Float](repeating: 0, count: 8)
    let name = "Vivify/CustomObjects/CustomNote"
    let fields = "float3 p [[user(TEXCOORD0)]]; float f [[user(TEXCOORD3)]]; " +
                 "float3 n [[user(TEXCOORD1)]]; float3 d [[user(TEXCOORD2)]];"
    let list = try JSONDecoder().decode([Pair].self, from: Data(contentsOf: song))
    for layer in 0...1 {
        for instanced in [false, true] {
            let id = instanced ? " uint i [[user(SV_InstanceID0)]];" : ""
            let variant = 4 + layer + (instanced ? 2 : 0)
            for sign in [-1, 1] {
                let setup = "v.p = float3(uv*0.02, 0.1); v.f = 0; v.n = float3(0,0,1); " +
                            "v.d = float3(0,0,\(sign));" + (instanced ? " v.i = eye;" : "")
                let props: [Float] = [0.2, 0.6, 0.9, 0]
                let globals = offsets + [0, 0, 0, 0, 0, 0.02, 1]
                let slices = try shade(notes, name: name, variant: variant, fields: fields + id, setup: setup,
                                       inputs: instanced ? [globals, [0], props] : [globals, props], lit: true)
                for rgba in slices {
                    try check(rgba.allSatisfy(\.isFinite) && rgba[0] > 0 && rgba[0] < rgba[1] && rgba[1] < rgba[2],
                              "Lost note color on side \(sign) in f\(variant)")
                    try check(abs(rgba[2] - (sign < 0 ? 1.18 : 0.18)) < 0.002, "Unexpected note brightness")
                }
            }
        }
        let count = layer + 1
        print("Verified two-sided note colors, ordinary and instanced, layers", count)
        try checkInflection(song, layers: count)
        let fragment = 2 + layer
        guard let background = materials["Black-\(fragment)"], let flower = materials["FlowerTiddle-\(fragment)"],
              let mountains = materials["EndingMountains-\(fragment)"] else { throw Check.failed("Missing material") }
        try checkSky(song, layers: count, background: background, flower: flower)
        try checkMountain(song, variant: fragment, globals: mountains)
        let black = texture(.rgba16Float, count, cpu: true)
        let zeros = [UInt16](repeating: 0, count: edge * edge * 4)
        for slice in 0..<count {
            zeros.withUnsafeBytes {
                black.replace(region: region, mipmapLevel: 0, slice: slice, withBytes: $0.baseAddress!,
                              bytesPerRow: edge * 8, bytesPerImage: edge * edge * 8)
            }
        }
        let prefix = "You/EdgeHighlights s0 p0 v\(layer) "
        guard let pair = list.first(where: { $0.label.hasPrefix(prefix) }) else { throw Check.failed(prefix) }
        let state = try makeState(pair, song.deletingLastPathComponent())
        for steps: Float in [0, Float(bitPattern: 1), 1.59, Float(bitPattern: UInt32.max)] {
            let out = try draw(state, black, count, offsets + [0.138, steps, 0.058, 0])
            for i in 0..<count {
                try check(pixels(out, i).allSatisfy { $0 == 0 }, "Black source changed during blur")
            }
        }
        for opacity: Float in [0, 0.05, 0.5, 1] {
            let panels = try shade(song, name: "You/BuildupPanel", variant: 2 + layer,
                                   fields: "float2 uv [[user(TEXCOORD0)]];", setup: "v.uv = uv;",
                                   inputs: [offsets + [12.5, opacity, 20.4], [0, 93]])
            for values in panels {
                try check(values.allSatisfy(\.isFinite), "Nonfinite panel")
                try check(opacity < 0.1 ? values.allSatisfy { $0 == 0 } : values.contains { $0 > 0 },
                          "Incorrect buildup fade")
            }
        }
        print("Verified black blur source, zero samples and panel fade, layers", count)
    }
}

func run() throws {
    let args = CommandLine.arguments
    guard (3...7).contains(args.count) else { throw Check.failed("Expected depth and map pipeline manifests") }
    if args.count >= 4 {
        try grass(URL(fileURLWithPath: args[3]))
        try checkColors(URL(fileURLWithPath: args[2]), notes: URL(fileURLWithPath: args[3]))
    }
    if args.count >= 5 { try bloom(URL(fileURLWithPath: args[4])) }
    if args.count >= 6 { try grass(URL(fileURLWithPath: args[5]), long: true) }
    if args.count >= 7 {
        try testExpanded(URL(fileURLWithPath: args[4]), URL(fileURLWithPath: args[6]))
    }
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
