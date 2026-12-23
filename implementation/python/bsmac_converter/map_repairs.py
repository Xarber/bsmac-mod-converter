# SPDX-License-Identifier: AGPL-3.0-only
"""Narrow repairs identified by exact source program and bundle fingerprints."""
import bisect
import hashlib
import re


def _digest(data):
    return hashlib.sha256(data).hexdigest()


def _one(source, pattern, replacement):
    result, count = re.subn(pattern, replacement, source)
    if count != 1:
        raise ValueError("Unexpected translation of a recognized Vivify program")
    return result


def _note(source):
    # A two-sided shell can have a negative view-normal dot. Only the glossy
    # lobe uses pow(dot, 50). Retain the signed term for the diffuse ramp.
    source = _one(source,
                  r"(\b(u_xlat\d+(?:\.x)?) = )log2\(\2\)(?=;\s*\2 = \2 \* 50\.0;)",
                  r"\1log2(clamp(\2, 1.0e-8f, 1.0f))")
    # The cut plane temporarily has zero length while debris initializes.
    return _one(source, r"(\b(u_xlat\d+\.x) = \2 / )(u_xlat\d+(?:\.x)?);",
                r"\1max(\3, 1.0e-8f);")


def _veins(source):
    # The authored strip crosses the end of the square-root curve. Collapse
    # the radius continuously at that point, keeping valid motion intact.
    return _one(source,
                r"(\b(u_xlat\d+\.x) = )rsqrt\(\2\);\s*\2 = float\(1\.0\) / \2;",
                r"\1sqrt(max(\2, 0.0f));")


def _mountains(source):
    # Imported half normals can be slightly longer than one. Keep the
    # original soft shadows, HDR output and distance-dependent illumination.
    source = _one(source, r"rsqrt\((u_xlat\d+\.x)\)", r"rsqrt(max(\1, 1.0e-20f))")
    source = _one(source, r"log2\((u_xlat\d+\.x)\)(?=;\s*\1 = \1 \* FGlobals\._ShadowHarshness;)",
                  r"log2(clamp(\1, 1.0e-20f, 1.0f))")
    # Keep these low display-space levels dark on the linear HDR target.
    # Apply the transfer after the authored light and fog, excluding alpha.
    return _one(source, r"(?=output\.SV_Target0\.w = 0\.0;)",
                "output.SV_Target0.xyz = pow(max(output.SV_Target0.xyz, 0.0f), float3(2.2f));\n    ")


def _backdrop(source):
    # The opaque outer shell spans the camera even when its entire surface
    # falls past the far plane. Move only that shell to reversed-Z far depth.
    # SimpleColor is also used on the much smaller flower and outro props.
    return _one(source, r"(?=return output;)",
                "if (dot(u_xlat0.xyz, u_xlat0.xyz) > 4000000.0f)\n"
                "        output.mtl_Position.z = max(output.mtl_Position.z, 0.0f);\n    ")


def _sky(source):
    # Keep the inner sky in front of the shell for shorter camera ranges.
    return _one(source, r"(?=return output;)",
                "output.mtl_Position.z = max(output.mtl_Position.z, 1.0e-7f * output.mtl_Position.w);\n    ")


def _mirrors(source):
    # SetMaterialProperty animates the ShaderLab float, but the compiled
    # pixel program loads an int. Preserve integer uploads as well.
    return _one(source, r"float\(FGlobals\._Mirrors\)",
                "(FGlobals._Mirrors >= 0x3f800000 && FGlobals._Mirrors <= 0x42800000\n"
                "        ? floor(as_type<float>(FGlobals._Mirrors)) : float(clamp(FGlobals._Mirrors, 0, 64)))")


def _blur_steps(source, references):
    # This map declares a ShaderLab Float but the program consumes an int.
    # Convert a float bit pattern only inside its valid sample range. Bound
    # the loop even for malformed values and preserve the source on zero taps.
    if source.count("FGlobals._BlurSteps") != references:
        raise ValueError("Unexpected blur uniform")
    source = source.replace("FGlobals._BlurSteps", "bsmacSteps")
    return _one(source, r"(?=\bu_xlati\d+ = 0 - bsmacSteps;)",
                  "int bsmacRaw = FGlobals._BlurSteps;\n"
                  "    int bsmacSteps = bsmacRaw >= 0x3f800000 && bsmacRaw <= 0x42800000\n"
                  "        ? int(as_type<float>(bsmacRaw)) : (bsmacRaw > 64 ? 0 : max(bsmacRaw, 0));\n    ")


def _drop(source):
    # With zero steps the only tap is the center. Divide its zero offset by
    # one and retain the original (2 * steps + 1) sample normalization.
    return _one(_blur_steps(source, 4), r"float\(bsmacSteps\)", "float(max(bsmacSteps, 1))")


def _edge(source):
    source = _blur_steps(source, 3)
    return _one(source, r"float\((u_xlatu\d+)\)(?=;\s*u_xlat\d+\.xyz = u_xlat\d+\.xyz / )",
                r"float(max(\1, 1u))")


def _panel(source):
    # Negative pow inputs would reach D3D saturation as NaN (zero). Keep
    # the fade transparent there, including on fast-math Metal drivers.
    return _one(source, r"(\bMtl_FragmentOut output;)",
                r"\1" + "\n    if (FGlobals._Opacity < 0.1f) { output.SV_Target0 = float4(0.0f); return output; }")


PROGRAMS = {
    "867dd8cfb7c39ca09f24db47de4dec81ee765bfcbd620e2b4814fbf73fe57013": _backdrop,
    "db11f53c2f4b65380f6c650084d73ce011fbb2e214c2f70372bd68e83b123080": _backdrop,
    "0f2e5b6a434e6f0a7faabc2231132f5f188f76d3d238d3024cfa2c385cb8b4c7": _sky,
    "5e0941575e93d0fdfd9a201d7c4b98c7c04fb5cb121d6cb260e1f0e55e4a98c1": _sky,
    "1a6f7e34d900fc8aeca0b6add9f15a1927139815bfe167d97e83aacf915cbb9c": _mirrors,
    "891d6e019bf189f66e2c9a62e06ec02f797e5ac1b8fdbd382ff0939ef1d86938": _mirrors,
    "7104655aa3e54765490afd540fcb007c4da5c078deb730fa639522dedcc1255b": _drop,
    "eab161648a636eb3f36d2a0a4ef00b06e75a0e22e008bdcf7543d1631357f5c9": _drop,
    "4afae7d5daded5970de0961e00a62fda538561afc48deeee0735675df195ef33": _drop,
    "ec185542bd27a52993dcaa3b87e6f5ce22275b6597ec1b75c240e62bb02ee6b2": _drop,
    "6ad05e15c08235f5e933a1ac2eb1e9e47bf9f2435769d380a6a567a4abf6545f": _note,
    "e48eab4898c5c808adab22fecbc1ce0d576ca38c061609835c1dba5e285b6e58": _note,
    "22f21a55cac11258ab36abe13800255bce5c71b5e3fcc16ac634ed6e864a8f01": _note,
    "80ddcec1b1eaf7ab3553793ba6b7c695b820548db9d00f3a97802e870b349e83": _note,
    "4685550c4eddd510e634d2d80d95e9751f68f1e50aacc0602c0564d0cd561548": _veins,
    "6e79a29fba55d595d44cb5419a21f83fedf7cba15c4f7c238e774c94aca341d3": _veins,
    "47d289ac0917ac3841e14a1033e7de1051c3e874b600e069e80672ba6da68823": _mountains,
    "bea0a6407ed92219d0f4e30a1eb8734b01d79daba2a75327b13e2dbd445a05a8": _mountains,
    "a7be228390e2d3cbd2fa2dca857a1730ae5afbbf076f2fc1f081e4f088843d52": _edge,
    "543f0b4e2b0838b2d5dcd281fcf4e9e36f292ed7b870b875ec902b8e1bdf1a64": _edge,
    "9a336238d113e4a5aacfc091678919e2620e9ef93d36d23d570cb327ba8df756": _panel,
    "e8583cd5c5dd78db1c53ca44ae8584e1d7609f519bae319694b3ac2a8b7c966c": _panel,
}


def repair_math(source, bytecode):
    repair = PROGRAMS.get(_digest(bytecode))
    return repair(source) if repair else source


# The chart requests a leading underscore for debris, but not for arrows
# or dots. An alias points to the same GameObject and preload range. Pin
# both serialized catalogs. Neither prefab nor map metadata needs editing.
ORIGINAL = "1db7c740e1f0d60628ad0b6cc41299cb5f3ad5fd35f8be360f648fb5dbdf3df4"
ALIASED = "5b850810786bb906615df5be81e500bc07ae0f3f81c18ee32e619f7851f59701"
PREFIX = "assets/yoi okashi/assets/custom objects/"
DEBRIS = PREFIX + "customnotedebris.prefab"
ALIAS = PREFIX + "_customnotedebris.prefab"


def alias_debris(obj):
    if _digest(obj.get_raw_data()) != ORIGINAL:
        return
    tree = obj.read_typetree()
    rows = tree["m_Container"]
    assets = dict(rows)
    if ALIAS in assets or DEBRIS not in assets or len(assets) != len(rows):
        raise ValueError("Unexpected debris catalog")
    bisect.insort(rows, (ALIAS, assets[DEBRIS]))
    if _digest(obj.save_typetree(tree)) != ALIASED:
        raise ValueError("Unexpected serialized debris alias")


def verify_catalog(original, converted):
    if _digest(original) == ORIGINAL:
        return _digest(converted) == ALIASED
    return original == converted
