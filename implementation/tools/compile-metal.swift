// SPDX-License-Identifier: AGPL-3.0-only
import Foundation
import Metal

guard let device = MTLCreateSystemDefaultDevice() else {
    fatalError("Metal unavailable")
}

print("GPU: \(device.name)")

var passed = 0
var failed = 0

let arguments = Array(CommandLine.arguments.dropFirst())
struct Pipeline: Decodable {
    let label: String
    let vertex: String
    let fragment: String
}

enum CheckError: Error {
    case unsupported(String)
}

func verifyPipelines(_ path: String, sampleCount: Int) throws {
    let url = URL(fileURLWithPath: path)
    let pairs = try JSONDecoder().decode([Pipeline].self, from: Data(contentsOf: url))
    guard !pairs.isEmpty, device.supportsTextureSampleCount(sampleCount) else {
        throw CheckError.unsupported("No programs or unsupported sample count")
    }
    let folder = url.deletingLastPathComponent()
    var functions = [String: (MTLFunction, Int)]()
    var remaining = [String: Int]()
    for pair in pairs {
        remaining[pair.vertex, default: 0] += 1
        remaining[pair.fragment, default: 0] += 1
    }
    func function(_ hash: String) throws -> (MTLFunction, Int) {
        if let result = functions[hash] { return result }
        guard hash.count == 64 && hash.allSatisfy({ $0.isHexDigit }) else {
            throw CheckError.unsupported("Invalid shader key")
        }
        let source = try String(contentsOf: folder.appendingPathComponent(hash + ".metal"), encoding: .utf8)
        let library = try device.makeLibrary(source: source, options: nil)
        let constants = MTLFunctionConstantValues()
        var mask: UInt32 = 0x76543210
        var baseInstance = true
        constants.setConstantValue(&mask, type: .uint, index: 1)
        constants.setConstantValue(&baseInstance, type: .bool, index: 4)
        let fn = try library.makeFunction(name: "xlatMtlMain", constantValues: constants)
        let colors = (0..<8).filter { source.contains("color(rp_output_remap_\($0))") }.count
        let result = (fn, colors)
        functions[hash] = result
        return result
    }
    for pair in pairs {
        autoreleasepool {
            do {
                let (vertex, _) = try function(pair.vertex)
                let (fragment, targets) = try function(pair.fragment)
                let desc = MTLRenderPipelineDescriptor()
                desc.label = pair.label
                desc.inputPrimitiveTopology = .triangle
                desc.vertexFunction = vertex
                desc.fragmentFunction = fragment
                desc.rasterSampleCount = sampleCount
                desc.depthAttachmentPixelFormat = .depth32Float_stencil8
                desc.stencilAttachmentPixelFormat = .depth32Float_stencil8
                for i in 0..<max(1, targets) { desc.colorAttachments[i].pixelFormat = .rgba16Float }
                let layout = MTLVertexDescriptor()
                var stride = 0
                for item in vertex.vertexAttributes ?? [] where item.isActive {
                    let attr = layout.attributes[item.attributeIndex]!
                    attr.offset = stride
                    attr.bufferIndex = 30
                    switch item.attributeType {
                    case .float, .float2, .float3, .float4: attr.format = .float4
                    case .int, .int2, .int3, .int4: attr.format = .int4
                    case .uint, .uint2, .uint3, .uint4: attr.format = .uint4
                    default: throw CheckError.unsupported("Vertex type \(item.attributeType.rawValue)")
                    }
                    stride += 16
                }
                layout.layouts[30].stride = max(16, stride)
                desc.vertexDescriptor = layout
                _ = try device.makeRenderPipelineState(descriptor: desc)
                passed += 1
            } catch {
                print("LINK FAILED", pair.label, error)
                failed += 1
            }
            for key in [pair.fragment, pair.vertex] {
                remaining[key, default: 0] -= 1
                if remaining[key] == 0 { functions.removeValue(forKey: key) }
            }
        }
    }
    print("Linked \(passed) pipelines, \(sampleCount)x sampling, \(failed) failures")
}

if arguments.first == "--pipelines", arguments.count == 3, let samples = Int(arguments[2]) {
    do {
        try verifyPipelines(arguments[1], sampleCount: samples)
        exit(failed == 0 ? 0 : 1)
    } catch {
        print("Metal pipeline validation failed", error)
        exit(1)
    }
}


let paths: [String]
if arguments.first == "--manifest", arguments.count == 2 {
    paths = try String(contentsOfFile: arguments[1], encoding: .utf8).split(separator: "\n").map(String.init)
} else {
    paths = arguments
}
for path in paths {
    let url = URL(fileURLWithPath: path)

    print("\n=== \(url.lastPathComponent) ===")

    do {
        let source = try String(
            contentsOf: url,
            encoding: .utf8
        )

        let library = try device.makeLibrary(
            source: source,
            options: nil
        )

        print("Functions:", library.functionNames)
        print("COMPILATION SUCCESS")

        passed += 1
    } catch {
        print("COMPILATION FAILED:", error)
        failed += 1
    }
}

print("\n=== FINAL RESULTS ===")
print("Compiled:", passed)
print("Failed:", failed)

exit(failed == 0 ? 0 : 1)
