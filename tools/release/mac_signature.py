"""Verifies the ad-hoc code signature of the Mac app in a release zip, with no Mac: what `codesign --verify --deep
--strict` checks on an app signed as Unity signs ours. An ad-hoc signature has no certificate, only SHA-256 hashes, so
recomputing them is the whole check. Anything it can't read is a failure, never a pass.
The format: Apple's TN3126 and cs_blobs.h (xnu)."""
import hashlib
import plistlib
import struct

ARM64 = (0xFEEDFACF, 0x0100000C, 0)  # a thin 64-bit Mach-O, its cpu type and subtype
LC_CODE_SIGNATURE = 0x1D
SUPERBLOB, CODE_DIRECTORY = 0xFADE0CC0, 0xFADE0C02
CODE_DIRECTORY_SLOT, CMS_SLOT = 0, 0x10000  # the CMS slot holds a certificate signature, empty when ad hoc
INFO_SLOT, RESOURCES_SLOT = 1, 3
ADHOC = 0x2
SHA256 = (32, 2)  # a CodeDirectory's hash size and hash type


def sha256(data):
    return hashlib.sha256(data).digest()


def signature_blobs(code):
    """The parts of a Mach-O's embedded signature as {slot: bytes}, and the offset where the signature starts."""
    magic, cpu, subtype, _, commands = struct.unpack_from("<5I", code)
    if (magic, cpu, subtype & 0xFFFFFF) != ARM64:
        raise ValueError("is not arm64 only")
    at = 32
    for _ in range(commands):
        command, size = struct.unpack_from("<2I", code, at)
        if command == LC_CODE_SIGNATURE:
            break
        at += size
    else:
        raise ValueError("is not signed")
    start, size = struct.unpack_from("<2I", code, at + 8)
    if start + size != len(code):
        raise ValueError("does not end with its signature")
    magic, _, count = struct.unpack_from(">3I", code, start)
    if magic != SUPERBLOB:
        raise ValueError("has no readable signature")
    blobs = {}
    for i in range(count):
        slot, offset = struct.unpack_from(">2I", code, start + 12 + 8 * i)
        length, = struct.unpack_from(">I", code, start + offset + 4)
        blobs[slot] = code[start + offset:start + offset + length]
    return blobs, start


def verify_code(code, sealed=None):
    """The cdhash of a signed Mach-O; ValueError when its signature does not hold. `sealed` is what its special slots
    cover outside the file, as {slot: bytes}."""
    blobs, start = signature_blobs(code)
    directory = blobs.get(CODE_DIRECTORY_SLOT, b"")
    magic, _, _, flags, hashes, _, specials, pages, limit = struct.unpack_from(">9I", directory)
    *hashing, _, page_bits = struct.unpack_from("4B", directory, 36)
    if magic != CODE_DIRECTORY or tuple(hashing) != SHA256 or not flags & ADHOC:
        raise ValueError("is not signed ad hoc with SHA-256, the only signature this check reads")
    if limit != start:
        raise ValueError("has code its signature does not cover")

    def recorded(slot):
        return directory[hashes + 32 * slot:hashes + 32 * (slot + 1)]

    page = 1 << page_bits
    if pages != -(-limit // page) or any(sha256(code[i * page:min((i + 1) * page, limit)]) != recorded(i) for i in range(pages)):
        raise ValueError("was changed after it was signed")
    covered = blobs | (sealed or {})
    loose = [slot for slot in covered if slot not in (CODE_DIRECTORY_SLOT, CMS_SLOT) and not 1 <= slot <= specials]
    if loose:
        raise ValueError(f"has a signature that leaves slots {loose} unsealed")
    for slot in range(1, specials + 1):
        if recorded(-slot) != (sha256(covered[slot]) if slot in covered else bytes(32)):
            raise ValueError(f"has a signature that does not match what it seals (slot {slot})")
    return sha256(directory)[:20]


def signature_failures(files):
    """What is wrong with the signature of the app whose files these are, as {path in the .app: bytes}."""
    binary, info, resources = (f"Contents/{name}" for name in ("MacOS/SnowboardAnywhere", "Info.plist", "_CodeSignature/CodeResources"))
    missing = [f"The Mac app has no {name}." for name in (binary, info, resources) if name not in files]
    if missing:
        return missing
    fails = []

    def check(name, holds):
        try:
            if not holds():
                fails.append(f"The Mac app's {name} is not the one that was signed.")
        except (ValueError, struct.error) as e:
            fails.append(f"The Mac app's {name} {e}.")

    check(binary, lambda: verify_code(files[binary], {INFO_SLOT: files[info], RESOURCES_SLOT: files[resources]}))
    if fails:
        return fails  # the list of sealed files is only worth reading once the binary vouches for it
    seals = {f"Contents/{name}": seal for name, seal in plistlib.loads(files[resources])["files2"].items()}
    for name in sorted(files.keys() - seals.keys() - {binary, info, resources}):
        fails.append(f"The Mac app holds {name}, which its signature does not list.")
    for name, seal in seals.items():
        if name not in files:
            fails.append(f"The Mac app has no {name}, which its signature lists.")
        elif "cdhash" in seal:
            check(name, lambda: verify_code(files[name]) == seal["cdhash"])
        else:
            check(name, lambda: sha256(files[name]) == seal.get("hash2"))
    return fails
