#!/bin/bash
# Pure-logic tests (no external tools). Usage: logic-tests.sh "<command that runs the test exe>"
#   Linux: logic-tests.sh "mono /tmp/t/t.exe"      Windows: logic-tests.sh "./t.exe"
T=${1:?usage: logic-tests.sh "<test exe command>"}
fail=0; n=0
check() { # check <name> <expected> <actual>
  n=$((n+1))
  if [ "$2" == "$3" ]; then echo "ok   $1"; else echo "FAIL $1: expected [$2] got [$3]"; fail=$((fail+1)); fi
}
tag() { $T magisktag "$@" | tr -d '\r'; }
pump() { $T pumplines "$1" | tr -d '\r' | paste -sd, -; }

check "tag major resolves to newest 26.x"   "v26.4"  "$(tag 26 v27.0 v26.4 v26.3 v25.2)"
check "tag v-prefixed major"                "v26.4"  "$(tag v26 v27.0 v26.4 v26.3)"
check "tag exact minor"                     "v26.3"  "$(tag 26.3 v26.4 v26.3)"
check "tag exact with v"                    "v26.4"  "$(tag v26.4 v26.4 v26.3)"
check "tag missing minor"                   "null"   "$(tag 26.9 v26.4 v26.3)"
check "tag missing major"                   "null"   "$(tag 30 v27.0 v26.4)"
check "tag ignores canary"                  "v26.1"  "$(tag 26 canary-27001 v26.1)"
check "tag numeric order 26.10 > 26.9"      "v26.10" "$(tag 26 v26.9 v26.10 v26.2)"

check "pump CRLF lines go to the log"       "L:Begin,L:Download Succeeded." "$(pump 'Begin\r\nDownload Succeeded.\r\n')"
check "pump LF lines go to the log"         "L:a,L:b" "$(pump 'a\nb\n')"
check "pump CRLF percent line is status"    "S:5% of image data has been sent" "$(pump '5% of image data has been sent\r\n')"
check "pump CR-only progress is status"     "S:10%,S:20%,S:30%" "$(pump '10%\r20%\r30%\n')"
check "pump mixed"                          "L:Connecting,S:50% done,L:OK" "$(pump 'Connecting\r\n50% done\r\nOK\r\n')"

BK=$(mktemp -d); bk() { $T backuptest "$BK" | tr -d "" | grep "^$1:" | head -1; }
check "backup candidates skip gpt and scatter" "candidates:a.img,b.img" "$(bk candidates)"
check "backup sha256 of AAAA" "hash:63c1dd951ffedf6f7fd968ad4efa39b8ed584f162f46e715114ee184f8de9201" "$(bk hash)"
check "backup manifest roundtrip" "roundtrip:24,2026-01-01T00:00:00.0000000Z,2" "$(bk roundtrip)"
check "backup verify clean" "verify1:" "$(bk verify1)"
check "backup restore set = originals with an edited twin" "restoreset:a.img" "$(bk restoreset)"
check "backup verify detects changed file" "verify2:b.img:hash" "$(bk verify2)"
check "backup verify only the restore set" "verify-only-a:" "$(bk verify-only-a)"
check "backup expiry boundary and never" "expired:False,True,False" "$(bk expired)"
check "backup remaining time" "remaining:18,True" "$(bk remaining)"
check "backup expire deletes only listed originals" "expire:2 gpt=True edited=True manifest=False a=False" "$(bk expire)"
mc() { $T mustconvert "$@" | tr -d '\r'; }
check "vendor ext4 must convert"             "True"  "$(mc vendor EXT4 100 vendor system)"
check "vendor erofs must convert"            "True"  "$(mc vendor EROFS 100 vendor)"
check "vendor_a must convert"                "True"  "$(mc vendor_a EROFS 100 vendor_a vendor_b system_a)"
check "vendor_b with vendor_a is copied"     "False" "$(mc vendor_b EROFS 100 vendor_a vendor_b)"
check "vendor_b alone must convert"          "True"  "$(mc vendor_b EROFS 100 vendor_b)"
check "raw vendor cannot be converted"       "False" "$(mc vendor RAW 100 vendor)"
check "empty vendor is skipped"              "False" "$(mc vendor EXT4 0 vendor)"
check "system is not forced"                 "False" "$(mc system EROFS 100 system vendor)"

sdt() { rm -rf "$SD"; mkdir -p "$SD"; $T spdumptest "$SD" | tr -d '\r' | grep "^$1:" | head -1; }
SD=$(mktemp -d)
check "gpt check: real / zeros / null"          "gptok:True,False,False" "$(sdt gptok)"
check "full-dump length ends at last selected"  "range:98000" "$(sdt range)"
check "split cuts partitions, skips truncated"  "split:boot_a,super skipped=userdata" "$(sdt split)"
check "split content is byte exact"             "content:32768,True,524288,True,False" "$(sdt content)"
check "edit-partition preset names"             "preset:True,False,True,False,True,True,True,True" "$(sdt preset)"
check "range readback config attributes"        "rangecfg:True,True,True,True,False" "$(sdt rangecfg)"
check "range config with a scatter adds a disabled rom entry" "rangecfg2:True,True,True" "$(sdt rangecfg2)"
check "flash-by-name config (no scatter)"       "flashcfg:True,True,True,False" "$(sdt flashcfg)"
check "scatter from gpt lists all partitions"   "scatter:pgpt,boot_a,lk_a,super,userdata,sgpt" "$(sdt scatter)"
check "scatter flags only dumped as download"   "scatterdl:boot_a,super" "$(sdt scatterdl)"
check "scatter keeps real start and size"       "scattersize:18000,80000" "$(sdt scattersize)"
check "SP flash list reads the new scatter"     "enabled:2" "$(sdt enabled)"
check "minimal scatter has only pgpt"           "minimal:pgpt,MT6765_empty_scatter.txt" "$(sdt minimal)"
check "part-id candidates (SP sample first)"    "partids:34,8|34,2,3|32,1" "$(sdt partids)"
check "preloader magic check"                   "preloader:True,False,False" "$(sdt preloader)"

check "range over 4 GiB is split (SP length is 32-bit)" "chunks:6,True,True,1" "$(sdt chunks)"

sdu() { $T unlock | tr -d '\r' | grep "^$1:" | head -1 | sed "s/^$1://"; }
check "unlock: mtkclient is tried before fastboot" "mtkclient (DA, seccfg)|fastboot flashing unlock" "$(sdu unlockorder)"
check "unlock: falls back to fastboot when mtkclient fails" "mtkclient (DA, seccfg)|fastboot flashing unlock=>fastboot flashing unlock" "$(sdu unlockfallback)"
check "unlock: no method works -> none" "True" "$(sdu unlocknone)"
check "unlock: fastboot output judged correctly" "True,False,False" "$(sdu fbok)"
check "unlock: user can pick fastboot only or mtkclient only" "fastboot flashing unlock=>mtkclient (DA, seccfg)=>2" "$(sdu unlockchoice)"
check "lock: command and data-loss warning" "da seccfg lock|True" "$(sdu locktest)"
check "unlock: commands and warnings" "da seccfg unlock|flashing unlock|True|True" "$(sdu unlockargs)"
sft() { rm -rf "$SD"; mkdir -p "$SD"; $T safety "$SD" | tr -d '\r' | grep "^$1:" | head -1; }
check "preloader read from eMMC boot1 (EMMC_BOOT header) is recognized" "plcheck:True,True,False,True,False" "$(sft plcheck)"
check "device-unique partitions (vendor is_download:false) are blocked" "unique:18/18,False,False" "$(sft unique)"
check "scatter flash skips device-unique partitions" "enabledskip:boot_a" "$(sft enabledskip)"
check "dump scatter never marks device-unique partitions for download" "scatteruniq:boot_a" "$(sft scatteruniq)"
check "flash-by-name refuses device-unique partitions" "byname:blocked" "$(sft byname)"
check "all-zero image (empty slot) is not flashed" "zeroimg:True,True" "$(sft zeroimg)"
check "SP result: success / half-flash / nothing written" "spresult:True|protect2||False;False|boot_a,boot_b|STATUS_SEC_IMG_TYPE_MISMATCH|False;False|||True" "$(sft spresult)"
check "SP errors get a plain hint" "sphint:brom|zero|cable|cable|-" "$(sft sphint)"
check "SP console args redirect the log (-r), -b only reboots" 'spargs:-r -b -i "c.xml"|-r -i "c.xml" -p COM5' "$(sft spargs)"
did() { rm -rf "$SD"; mkdir -p "$SD"; $T deviceid "$SD" | tr -d '\r' | grep "^$1:" | head -1; }
check "device id: eMMC CID from SP's log" "didsp:150100474536424d42030ba390ae35e7|Samsung|GE6BMB" "$(did didsp)"
check "device id: CID from mtkclient, maker names, no CID" "didmtk:150100523331424142065459dcb0a2df|Samsung|R31BAB;90014a484247346132a0b1c2d3e4f5a6|SK hynix|HBG4a2;null" "$(did didmtk)"
check "device id: newest SP log since the run started" "didlogs:150100474536424d42030ba390ae35e7|Samsung|GE6BMB;null" "$(did didlogs)"
check "device id: project without one" "didnone:null" "$(did didnone)"
check "device id: saved with the project, compared" "didsave:150100474536424d42030ba390ae35e7|Samsung|GE6BMB;True,False,False" "$(did didsave)"
check "unlock uses the chosen transport (only index 0 is UsbDk)" "unlocktransport:usb,serial,serial,serial" "$(sft unlocktransport)"
check "flash progress: partition, percent, index, done" "flashprog:boot_a:0:1/3|boot_a:50:1/3|boot_a:100:1/3|super:0:2/3|super:50:2/3|super:100:2/3|super:100:2/3:done" "$(sft flashprog)"
check "device strip: short summary" "didsummary:Samsung GE6BMB · CID …a390ae35e7;—" "$(did didsummary)"
check "device strip: connected vs project line" "didstrip:⚠ מחובר Samsung R31BAB · הפרויקט Samsung GE6BMB|מכשיר: Samsung GE6BMB|פרויקט: Samsung GE6BMB (לא מחובר)|מכשיר: Samsung R31BAB (לא בפרויקט)|אין מכשיר מזוהה" "$(did didstrip)"
echo "Ran $n logic tests, $fail failed"
[ $fail -eq 0 ]
