#!/usr/bin/env bash
# vc30 档位收口批出包（坑80 修法：不传全局 -p:RuntimeIdentifiers，吃 csproj 自声明/TAOLIVE_TV_RIDS 条件属性；
# 五道闸照坑76 口径手动过齐：构建→ABI→签名(apksigner，坑78)→badging 版本锚→zip 平铺+SHA256+新旧包断言）
# 用法: deliver-vc30-gates.sh <csproj> <apk输出名.zip> <期望ABI:arm64-v8a|armeabi-v7a> <交付目录> [TV64]
set -euo pipefail
CSPROJ="$1"; NAME="$2"; WANT_ABI="$3"; OUTDIR="$4"; MODE="${5:-}"
case "$CSPROJ" in /*) ;; *) CSPROJ="$PWD/$CSPROJ" ;; esac # 相对路径先转绝对，REPO_ROOT 才能推到仓库根
REPO_ROOT="$(cd "$(dirname "$CSPROJ")/../.." && pwd)"
cd "$REPO_ROOT"
export DOTNET_gcServer=0
[ -d /root/workspace/.local/dotnet10 ] && export DOTNET_ROOT=/root/workspace/.local/dotnet10 && export PATH="$DOTNET_ROOT:$PATH"
[ -d /root/workspace/.local/jdk-21.0.13+9 ] && export JAVA_HOME=/root/workspace/.local/jdk-21.0.13+9
[ -d /root/workspace/.local/android-sdk ] && export ANDROID_HOME=/root/workspace/.local/android-sdk
[ "$MODE" = "TV64" ] && export TAOLIVE_TV_RIDS=android-arm64 || unset TAOLIVE_TV_RIDS || true
fail(){ echo "[出包闸-红] $1" >&2; exit 1; }

# ① 构建（无全局 RI 传参；坑70 -m:1 单线程防 OOM）
echo "[1/5] 构建 $CSPROJ (模式=$MODE)"
dotnet build "$CSPROJ" -c Release -m:1 \
  -p:AndroidSdkDirectory=/root/workspace/.local/android-sdk \
  -p:JavaSdkDirectory=/root/workspace/.local/jdk-21.0.13+9 \
  || fail "构建失败"

# ② 定位签名包 + ABI 核验
TF="$(grep -oP '(?<=<TargetFramework>)[^<]+' "$CSPROJ" | head -1)"
APK="$(ls src/$(basename "${CSPROJ%/*}")/bin/Release/$TF/com.*-Signed.apk 2>/dev/null | head -1)"
[ -n "${APK:-}" ] && [ -f "$APK" ] || fail "找不到 *-Signed.apk"
echo "[2/5] ABI 核验: $APK"
GOT="$(unzip -l "$APK" | grep -o 'lib/[^/]*/' | sort -u | sed 's|^lib/||; s|/$||' | tr '\n' ' ')"
echo "$GOT" | grep -qw "$WANT_ABI" || fail "包内缺 ABI $WANT_ABI（实有: $GOT）"
EXTRA="$(echo "$GOT" | tr ' ' '\n' | grep -vw "$WANT_ABI" | grep -v '^$' || true)"
[ -z "$EXTRA" ] || fail "包内混入多余 ABI: $EXTRA（实有: $GOT）"

# ③ 签名核验（坑78：v2 签名在 APK Signing Block，用 apksigner，不落 META-INF）
echo "[3/5] 签名核验"
APKSIGNER="$(ls /root/workspace/.local/android-sdk/build-tools/*/apksigner 2>/dev/null | sort | tail -1)"
[ -n "$APKSIGNER" ] || fail "找不到 apksigner"
"$APKSIGNER" verify "$APK" || fail "apksigner verify 不过"

# ④ badging 版本锚（坑24：AndroidManifest 字面量是唯一事实源）
echo "[4/5] badging 版本锚"
AAPT="$(ls /root/workspace/.local/android-sdk/build-tools/*/aapt 2>/dev/null | sort | tail -1)"
BADGING="$("$AAPT" dump badging "$APK")"
echo "$BADGING" | grep -E "^package:" | head -1
VC="$(echo "$BADGING" | grep -oP "versionCode='[^']+'" | head -1)"
case "$CSPROJ" in
  *Phone*) echo "$VC" | grep -q "versionCode='30'" || fail "手机 versionCode 锚不符（实得 $VC，应 30）" ;;
  *Tv*)    echo "$VC" | grep -q "versionCode='4'"  || fail "电视 versionCode 锚不符（实得 $VC，应 4）" ;;
esac
echo "$BADGING" | grep "versionName='1.0'" >/dev/null || fail "versionName 锚不符" # v25 修：不用 grep -q（pipefail 下提前退管偶发误红，2026-12-08 vc32 首跑实锤）

# ⑤ zip 平铺单文件 + SHA256 + 新旧包断言（坑81）
# v23 修（2026-12-08）：OUTDIR 传绝对路径时不得再拼 REPO_ROOT（v22 曾拼成 stage3/TaoLive//root/... 误落子目录）
case "$OUTDIR" in /*) DEST="$OUTDIR" ;; *) DEST="$REPO_ROOT/$OUTDIR" ;; esac
mkdir -p "$DEST"
ZIP="$DEST/$NAME"
rm -f "$ZIP"
( cd "$(dirname "$APK")" && zip -q -j "$ZIP" "$(basename "$APK")" )
CNT="$(unzip -l "$ZIP" | grep -c '\-Signed.apk')"
[ "$CNT" = "1" ] || fail "zip 内 apk 数=$CNT（必须恰好 1 个）"
SHA="$(sha256sum "$ZIP" | cut -d' ' -f1)"
echo "[5/5] 终验"
unzip -l "$ZIP"
echo "SHA-256: $SHA"
OLD="$(ls "$REPO_ROOT"/dist/常规版定版1.0-1208三档独立调教/*.zip 2>/dev/null | head -1)"
if [ -n "$OLD" ] && [ "$(sha256sum "$OLD" | cut -d' ' -f1)" = "$SHA" ]; then
  fail "新包 SHA 与上一交付包全等（坑81 陈旧残留假新），中止"
fi
echo "[出包闸-绿] $ZIP"
