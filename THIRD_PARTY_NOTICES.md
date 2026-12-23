# Third-party notices

reN4 ports code from FreeDock, and each ported file names its source at the top. It also includes three.js.

## FreeDock

- Source: https://github.com/agentkyo/freedock
- Ported: `src/freedock/device/protocol.py`, `src/freedock/device/n4.py`, `src/freedock/device/layout.py`
- Into: `src/ReN4.Device/Protocol/N4Protocol.cs`, `src/ReN4.Device/N4Device.cs`, `src/ReN4.Device/Models/DeviceModel.cs`

```text
MIT License

Copyright (c) 2026 agentkyo

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## three.js

- Source: https://github.com/mrdoob/three.js, version 0.188.0 from npm
- Copied by `tools/three/vendor.sh` into `src/ReN4.Web/wwwroot/lib/three`: `three.module.js`, `three.core.js`, `GLTFLoader.js`, `OrbitControls.js`, `RoomEnvironment.js`, `BufferGeometryUtils.js`, `SkeletonUtils.js`
- Changed: only the import paths, so the browser finds the files without an import map

```text
The MIT License

Copyright © 2010-2026 three.js authors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

## References used for facts only (no code copied)

- MiraboxSpace StreamDock-Device-SDK (MIT): USB ids and the N4/N4E image and input map.
- Bitfocus companion-surface-mirabox-stream-dock (MIT): input ids and command bytes.
- 4ndv/mirajazz (MPL-2.0): command bytes and the firmware feature report.

## GIPHY

La marca «Powered by GIPHY» en `src/ReN4.Web/wwwroot/powered-by-giphy.png` procede del [paquete oficial de atribución](https://media.giphy.com/giphy-attribution-marks.zip) y se usa según los [términos de la API](https://support.giphy.com/hc/en-us/articles/360028134111-GIPHY-API-Terms-of-Service).
