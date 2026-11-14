// Cross-compile every FFTA source for Cortex-M4F and emit .s / .su / .o.
//
// WHY THIS EXISTS
// ---------------
// UNFINISHED.md U-1 said for a long time that the library had never been
// built for the target it was written for, because no arm-none-eabi
// toolchain could be installed. That is true of the usual routes: the
// packaged toolchains publish their binaries as GitHub *release assets*,
// which this environment cannot reach. The way through is a WASM build of
// GCC that ships its binaries INSIDE an npm tarball.
//
//   npm install romdev-platform-gba@0.14.1
//
// That package carries cc1-arm (GCC 14.2.0), arm-none-eabi-as/ld/objcopy
// (binutils 2.42) as WebAssembly, plus newlib 4.4.0 headers. It is a GBA
// SDK; we use only the compiler and assembler, with our own Cortex-M4F
// flags. No part of the GBA runtime is linked.
//
// USAGE
//   node libs/FFT_lib/tools/arm_build.mjs [outDir]      (default: build/arm)
// THEN
//   python tools/ffta_stack_budget.py --arm-dir <outDir>
//   python libs/FFT_lib/tools/arm_measure.py <outDir>
//
// Exit code is 0 only if all 41 sources compile AND assemble with zero
// diagnostics at -Wall -Wextra -Werror.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const REPO = path.resolve(HERE, "..", "..", "..");
const OUT = path.resolve(process.argv[2] ?? path.join(REPO, "build", "arm"));

const PKG_NAME = "romdev-platform-gba";
let PKG;
for (const cand of [
  path.join(REPO, "node_modules", PKG_NAME),
  path.join(process.cwd(), "node_modules", PKG_NAME),
  "/tmp/arm/node_modules/" + PKG_NAME,
]) {
  if (fs.existsSync(path.join(cand, "wasm", "cc1-arm.mjs"))) { PKG = cand; break; }
}
if (!PKG) {
  console.error(
    `ARM toolchain not found.\n` +
    `  npm install ${PKG_NAME}@0.14.1\n` +
    `then re-run. (The binaries ship inside the npm tarball, which is why\n` +
    `this works where the usual arm-none-eabi packages do not.)`);
  process.exit(2);
}

const { runIsolated } = await import(
  path.join(PKG, "build", "_worker", "run.js"));

const GLUE_CC1 = path.join(PKG, "wasm", "cc1-arm.mjs");
const GLUE_AS = path.join(PKG, "wasm", "arm-none-eabi-as.mjs");
const SYSINC = path.join(PKG, "share", "gba", "lib", "libgba", "sysinclude");

const SRC = path.join(REPO, "libs/FFT_lib/src");
const INC = path.join(REPO, "libs/FFT_lib/include");
const PLAT = path.join(REPO, "libs/FFT_lib/platform");

// The target the library is written for: Cortex-M4F, hard float, single
// precision FPU. -Os because that is what MEMORY.md quotes.
const CPU = ["-mcpu=cortex-m4", "-mthumb", "-mfpu=fpv4-sp-d16", "-mfloat-abi=hard"];
const CFLAGS = [...CPU, "-std=c99", "-Wall", "-Wextra", "-Werror", "-Os",
                "-fstack-usage"];

fs.mkdirSync(OUT, { recursive: true });

const sources = fs.readdirSync(SRC).filter((f) => f.endsWith(".c")).sort();
const mounts = [
  { hostDir: SRC, vfsDir: "/work/src" },
  { hostDir: INC, vfsDir: "/work/include" },
  { hostDir: PLAT, vfsDir: "/work/platform" },
  { hostDir: SYSINC, vfsDir: "/work/sysinclude" },
];

let okC = 0, okA = 0;
const failures = [];

for (const s of sources) {
  const base = s.replace(/\.c$/, "");

  const cc1 = await runIsolated({
    gluePath: GLUE_CC1,
    argv: [
      ...CFLAGS,
      "-quiet", "-nostdinc",
      // cc1 is the compiler proper, not the gcc driver: without an
      // explicit dumpbase it writes the .su somewhere we never see.
      "-dumpbase", `/work/${base}`,
      "-iquote", "/work/src",
      "-I", "/work/include",
      "-I", "/work/platform",
      "-I", "/work/sysinclude",
      `/work/src/${s}`,
      "-o", `/work/${base}.s`,
    ],
    hostDirMounts: mounts,
    outputFiles: [
      { vfsPath: `/work/${base}.s`, encoding: "utf8" },
      { vfsPath: `/work/${base}.su`, encoding: "utf8" },
    ],
  });

  const asm = cc1.outputs[`/work/${base}.s`];
  if (cc1.exitCode !== 0 || !asm) {
    failures.push(`${s}: cc1 exit ${cc1.exitCode}\n${cc1.log}`);
    console.log(`FAIL cc1  ${s}  exit=${cc1.exitCode}`);
    if (cc1.log) console.log(cc1.log.split("\n").slice(0, 8).join("\n"));
    continue;
  }
  if (cc1.log && cc1.log.trim()) {
    // -Werror means warnings are already errors; anything on the log with
    // exit 0 is still worth refusing to call clean.
    failures.push(`${s}: cc1 diagnostics\n${cc1.log}`);
    console.log(`WARN cc1  ${s}: ${cc1.log.trim().split("\n")[0]}`);
  }
  okC++;
  fs.writeFileSync(path.join(OUT, `${base}.s`), asm);
  const su = cc1.outputs[`/work/${base}.su`];
  if (su) fs.writeFileSync(path.join(OUT, `${base}.su`), su);
  else console.log(`  (no .su emitted for ${base})`);

  const as = await runIsolated({
    gluePath: GLUE_AS,
    argv: [...CPU, `/work/${base}.s`, "-o", `/work/${base}.o`],
    inputFiles: [{ vfsPath: `/work/${base}.s`, encoding: "utf8", data: asm }],
    outputFiles: [{ vfsPath: `/work/${base}.o`, encoding: "base64" }],
  });
  if (as.exitCode !== 0 || !as.outputs[`/work/${base}.o`]) {
    failures.push(`${s}: as exit ${as.exitCode}\n${as.log}`);
    console.log(`FAIL as   ${s}  exit=${as.exitCode}`);
    continue;
  }
  okA++;
  fs.writeFileSync(path.join(OUT, `${base}.o`),
                   Buffer.from(as.outputs[`/work/${base}.o`], "base64"));
}

console.log(`\ncompiled ${okC}/${sources.length}, assembled ${okA}/${sources.length}`);
console.log(`output: ${OUT}`);
if (failures.length) {
  fs.writeFileSync(path.join(OUT, "FAILURES.txt"), failures.join("\n---\n"));
  console.log(`FAILURES.txt written`);
  process.exit(1);
}
console.log("OK: the whole library compiles and assembles for Cortex-M4F "
            + "at -Wall -Wextra -Werror -Os.");
process.exit(0);
