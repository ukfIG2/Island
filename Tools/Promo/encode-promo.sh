#!/usr/bin/env bash
# CAM-154: turns what "Resort Empire > Record Promo Video (30 s)" recorded (Temp/PromoFrames: 900 frames and the
# game's sound) into the two videos:
#   - the presentation video, 1920 x 1080 MP4 (H.264) with sound, written to the path given (default below);
#   - the in-game test ad, 1280 x 720 WebM (VP8) without sound, Assets/Resources/TestAd/test-ad.webm.
# The Unity editor on Linux imports WebM, not MP4, so the game gets WebM.
#
# Usage: Tools/Promo/encode-promo.sh [output.mp4]
set -euo pipefail
cd "$(dirname "$0")/../.."
frames=Temp/PromoFrames
out=${1:-$HOME/Island-promo/island-promo.mp4}
[ -f "$frames/frame_0000.jpg" ] || { echo "No frames in $frames: record the promo in Unity first." >&2; exit 1; }
mkdir -p "$(dirname "$out")" Assets/Resources/TestAd

if [ -f "$frames/audio.wav" ]; then
  ffmpeg -y -loglevel error -framerate 30 -i "$frames/frame_%04d.jpg" -i "$frames/audio.wav" \
    -af "afade=t=in:d=0.6,afade=t=out:st=28.8:d=1.2" \
    -c:v libx264 -preset slow -crf 18 -pix_fmt yuv420p -c:a aac -b:a 160k -shortest -movflags +faststart "$out"
else
  ffmpeg -y -loglevel error -framerate 30 -i "$frames/frame_%04d.jpg" \
    -c:v libx264 -preset slow -crf 18 -pix_fmt yuv420p -movflags +faststart "$out"
fi

ffmpeg -y -loglevel error -framerate 30 -i "$frames/frame_%04d.jpg" -vf scale=1280:720 \
  -c:v libvpx -b:v 2500k -crf 8 -an Assets/Resources/TestAd/test-ad.webm

ls -l "$out" Assets/Resources/TestAd/test-ad.webm
