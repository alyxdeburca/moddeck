set -euo pipefail
export HOME=/work NUGET_PACKAGES=/work/.nuget
[ -n "${ArisenToolsetVersion:-}" ] || { echo NO-TOOLSET-VERSION; exit 6; }
L=/work/log-cross-$ArisenToolsetVersion; mkdir -p "$L"
cd /work/src
P="ModDeck Mono/Arisen Studio Mono.csproj"
PROPS=(-p:Configuration=${ARISEN_CONFIG:-Release} -p:Platform=AnyCPU -p:RestoreProjectStyle=PackageReference -p:UseSharedCompilation=false)
M='Microsoft.Net.Compilers.Toolset.props'
free_kb() { df -P /work | awk 'NR==2{print $4}'; }
msbuild -version 2>&1 | tee "$L/version.log"
msbuild "$P" "${PROPS[@]}" -pp:"$L/pp.xml" >/dev/null
if grep -q 'PackageReference Include="DevExpress' "$L/pp.xml"; then echo DEVEXPRESS-IN-PP; exit 7; fi
if grep -qF "$M" "$L/pp.xml"; then echo MARKER-VACUOUS; exit 5; fi
[ "$(grep -c 'Name="ResolveNuGetPackageAssets"' "$L/pp.xml" || true)" -gt 0 ] || { echo PROBE-FAIL; exit 2; }
[ "$(free_kb)" -gt 2000000 ] || { echo DISK-LOW-BEFORE-RESTORE; exit 3; }
msbuild "$P" "${PROPS[@]}" -t:Restore 2>&1 | tee "$L/restore.log"
[ "$(free_kb)" -gt 1500000 ] || { echo DISK-LOW-AFTER-RESTORE; exit 3; }
msbuild "$P" "${PROPS[@]}" -pp:"$L/pp2.xml" >/dev/null
grep -qF "$M" "$L/pp2.xml" || { echo TOOLSET-NOT-WIRED; exit 4; }
msbuild "$P" "${PROPS[@]}" 2>&1 | tee "$L/build.log"
O="ModDeck Mono/bin/${ARISEN_CONFIG:-Release}"
[ "$(head -c2 "$O/ArisenStudioMono.exe")" = MZ ] || { echo NOT-MZ; exit 8; }
[ -f "$O/Newtonsoft.Json.dll" ] || { echo NO-NEWTONSOFT-BESIDE-EXE; exit 9; }
grep -q ' 0 Error(s)' "$L/build.log" || { echo BUILD-ERRORS; exit 10; }
echo BUILD-OK
