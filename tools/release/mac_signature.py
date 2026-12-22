"""Verifies the ad-hoc code signature of the Mac app in a release zip, with no Mac: what `codesign --verify --deep
--strict` checks on an app signed as Unity signs ours. An ad-hoc signature has no certificate, only SHA-256 hashes, so
recomputing them is the whole check. Anything it can't read is a failure, never a pass.
The format: Apple's TN3126 and cs_blobs.h (xnu)."""
import hashlib
import plistlib
import struct

BINARY = "Contents/MacOS/SnowboardAnywhere"
INFO = "Contents/Info.plist"
RESOURCES = "Contents/_CodeSignature/CodeResources"  # lists the hash of every other file

ARM64 = (0xFEEDFACF, 0x0100000C, 0)  # a thin 64-bit Mach-O, its cpu type and subtype
HEADER_SIZE = 32  # bytes before a Mach-O's load commands
LC_CODE_SIGNATURE = 0x1D
SUPERBLOB, CODE_DIRECTORY = 0xFADE0CC0, 0xFADE0C02
CODE_DIRECTORY_SLOT, CMS_SLOT = 0, 0x10000  # the CMS slot holds a certificate signature, empty when ad hoc
INFO_SLOT, RESOURCES_SLOT = 1, 3
ADHOC = 0x2
HASH_SIZE, SHA256_TYPE = 32, 2
CDHASH_SIZE = 20  # Apple cuts a CodeDirectory's own hash to this many bytes


def sha256(data):
    return hashlib.sha256(data).digest()


def signature_blobs(code):
    """The parts of a Mach-O's embedded signature as {slot: bytes}, and the offset where the signature starts."""
    magic, cpu, subtype, _, commands = struct.unpack_from("<5I", code)
    if (magic, cpu, subtype & 0xFFFFFF) != ARM64:
        raise ValueError("is not arm64 only")
    at = HEADER_SIZE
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
    hash_size, hash_type, _, page_bits = struct.unpack_from("4B", directory, 36)
    if magic != CODE_DIRECTORY or (hash_size, hash_type) != (HASH_SIZE, SHA256_TYPE) or not flags & ADHOC:
        raise ValueError("is not signed ad hoc with SHA-256, the only signature this check reads")
    if limit != start:
        raise ValueError("has code its signature does not cover")

    page = 1 << page_bits
    signed = [sha256(code[at:min(at + page, limit)]) for at in range(0, limit, page)]
    if pages != len(signed) or directory[hashes:hashes + HASH_SIZE * pages] != b"".join(signed):
        raise ValueError("was changed after it was signed")
    covered = blobs | (sealed or {})
    loose = [slot for slot in covered if slot not in (CODE_DIRECTORY_SLOT, CMS_SLOT) and not 1 <= slot <= specials]
    if loose:
        raise ValueError(f"has a signature that leaves slots {loose} unsealed")
    for slot in range(1, specials + 1):
        at = hashes - HASH_SIZE * slot  # the special slots sit before the code's hashes, counting down
        if directory[at:at + HASH_SIZE] != (sha256(covered[slot]) if slot in covered else bytes(HASH_SIZE)):
            raise ValueError(f"has a signature that does not match what it seals (slot {slot})")
    return sha256(directory)[:CDHASH_SIZE]


def signature_failures(files):
    """What is wrong with the signature of the app whose files these are, as {path in the .app: bytes}."""
    missing = [f"The Mac app has no {name}." for name in (BINARY, INFO, RESOURCES) if name not in files]
    if missing:
        return missing
    fails = []

    def check(name, holds):
        try:
            if not holds():
                fails.append(f"The Mac app's {name} is not the one that was signed.")
        except (ValueError, struct.error) as e:
            fails.append(f"The Mac app's {name} {e}.")

    check(BINARY, lambda: verify_code(files[BINARY], {INFO_SLOT: files[INFO], RESOURCES_SLOT: files[RESOURCES]}))
    if fails:
        return fails  # the list of sealed files is only worth reading once the binary vouches for it
    seals = {f"Contents/{name}": seal for name, seal in plistlib.loads(files[RESOURCES])["files2"].items()}
    for name in sorted(files.keys() - seals.keys() - {BINARY, INFO, RESOURCES}):
        fails.append(f"The Mac app holds {name}, which its signature does not list.")
    for name, seal in seals.items():
        if name not in files:
            fails.append(f"The Mac app has no {name}, which its signature lists.")
        elif "cdhash" in seal:
            check(name, lambda: verify_code(files[name]) == seal["cdhash"])
        else:
            check(name, lambda: sha256(files[name]) == seal.get("hash2"))
    return fails
