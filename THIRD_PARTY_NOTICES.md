# Third-party components

AudioGrab's own source code is released under the MIT License (see [LICENSE](LICENSE)).

## FFmpeg

The Windows release package includes FFmpeg as a separate executable:

- Version: FFmpeg 9.0.2, `ffmpeg-9.0.2-essentials_build-www.gyan.dev`
- Distribution: [gyan.dev FFmpeg builds](https://www.gyan.dev/ffmpeg/builds/)
- Upstream project: <https://ffmpeg.org/>
- Corresponding FFmpeg source for 9.0.2: <https://ffmpeg.org/releases/ffmpeg-9.0.2.tar.xz>
- License: GNU General Public License version 3 (GPLv3), because the build is configured with `--enable-gpl --enable-version3`
- License text: <https://www.gnu.org/licenses/gpl-3.0.txt>

AudioGrab invokes `ffmpeg.exe` as a separate process; it does not link FFmpeg libraries into
`AudioGrab.exe`. The FFmpeg binary is not committed to this repository. If you redistribute
AudioGrab together with FFmpeg, keep the FFmpeg notice and license with the copy and comply with
the GPLv3 source-availability requirements.
