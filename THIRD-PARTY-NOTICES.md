# Thông báo bên thứ ba — EduFocus

Phiên bản 1.3 · Ngày hiệu lực: 2026-12-12 · Áp dụng cho EduFocus 2.6.x–2.7.x (Desktop, Cloud Relay & Android — Phase 9)

EduFocus được phân phối dưới giấy phép MIT (xem [`LICENSE`](./LICENSE)). Bản phát hành
self-contained có kèm các thành phần bên thứ ba dưới đây. Tài liệu này liệt kê từng thành phần,
phiên bản, giấy phép, chủ sở hữu bản quyền và nguồn, kèm toàn văn giấy phép MIT, Apache-2.0,
BSD-3-Clause và LGPL-2.1 ở phần phụ lục.

Danh mục được đối chiếu với `EduFocus.deps.json` của bản build Release 2.0.0 (ngày 2026-10-30) và
không bao gồm gói chỉ dùng khi build/test.

## 1. Thành phần phân phối trong ứng dụng

### 1.1 Nền tảng .NET

| Thành phần | Phiên bản | Giấy phép | Bản quyền |
| --- | --- | --- | --- |
| Microsoft .NET Runtime (`Microsoft.NETCore.App.Runtime.win-x64`) | 10.0.12 | MIT | .NET Foundation and Contributors |
| Microsoft Windows Desktop Runtime (`Microsoft.WindowsDesktop.App.Runtime.win-x64`, gồm WPF và WinForms dùng cho tray icon) | 10.0.12 | MIT | .NET Foundation and Contributors |

Bản phân phối self-contained chứa các assembly của .NET runtime và Windows Desktop runtime. Các
thành phần đó có thêm thông báo bên thứ ba của Microsoft tại
<https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT>.

### 1.2 Thư viện quản lý (managed)

| Thành phần | Phiên bản | Giấy phép | Bản quyền |
| --- | --- | --- | --- |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | .NET Foundation and Contributors |
| Microsoft.Data.Sqlite.Core | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.EntityFrameworkCore | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.EntityFrameworkCore.Abstractions | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.EntityFrameworkCore.Relational | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.EntityFrameworkCore.Sqlite.Core | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.Caching.Abstractions | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.Caching.Memory | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.Configuration.Abstractions | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.DependencyInjection | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.DependencyModel | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.Logging | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.Logging.Abstractions | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.Options | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.Extensions.Primitives | 10.0.14 | MIT | .NET Foundation and Contributors |
| Microsoft.ML.OnnxRuntime | 1.31.0 | MIT | Microsoft Corporation |
| Microsoft.ML.OnnxRuntime.Managed | 1.31.0 | MIT | Microsoft Corporation |
| OpenCvSharp4 | 4.13.0.20260627 | Apache-2.0 | shimat và những người đóng góp |
| QRCoder | 1.8.1 | MIT | Raffael Herrmann |
| SQLitePCLRaw.bundle_e_sqlcipher | 2.1.11 | Apache-2.0 | Eric Sink, SourceGear LLC và những người đóng góp |
| SQLitePCLRaw.core | 2.1.13 | Apache-2.0 | Eric Sink, SourceGear LLC và những người đóng góp |
| SQLitePCLRaw.lib.e_sqlcipher | 2.1.11 | Apache-2.0 | Eric Sink, SourceGear LLC và những người đóng góp |
| SQLitePCLRaw.provider.e_sqlcipher | 2.1.11 | Apache-2.0 | Eric Sink, SourceGear LLC và những người đóng góp |
| System.Management | 10.0.14 | MIT | .NET Foundation and Contributors |
| System.Numerics.Tensors | 9.0.0 | MIT | .NET Foundation and Contributors |
| System.Security.Cryptography.ProtectedData | 10.0.0 | MIT | .NET Foundation and Contributors |
| ZXing.Net | 0.16.11 | Apache-2.0 | Michael Jahn |
| ZXing.Net.Maui | 0.10.4 | MIT | ZXing.Net.Maui contributors |

ONNX Runtime kèm theo các thành phần bên thứ ba khác của Microsoft; danh sách đầy đủ nằm trong
`ThirdPartyNotices.txt` của gói `Microsoft.ML.OnnxRuntime` 1.31.0 và tại
<https://github.com/microsoft/onnxruntime/blob/main/ThirdPartyNotices.txt>.

**UnifiedPush trên Android:** app dùng `org.unifiedpush.android:connector` (Apache-2.0) cùng runtime
Kotlin và Tink đi kèm. App không nhúng Google Play services, Firebase hay SDK độc quyền nào cho
thông báo đẩy; distributor ntfy là ứng dụng riêng do người dùng cài và cấu hình.

### 1.3 Thư viện native

| Thành phần | Phiên bản | Giấy phép | Bản quyền |
| --- | --- | --- | --- |
| SQLCipher (`e_sqlcipher.dll`, thông qua SQLitePCLRaw.lib.e_sqlcipher) | 4.5.2 đi kèm SQLitePCLRaw 2.1.11 | BSD-3-Clause | ZETETIC LLC |
| SQLite (`e_sqlcipher.dll` nhúng SQLite) | 3.x đi kèm SQLCipher 4.5.2 | Public Domain | — (xem <https://sqlite.org/copyright.html>) |
| OpenCV (`OpenCvSharpExtern.dll`, thông qua OpenCvSharp4.runtime.win) | 4.13.0 | Apache-2.0 | OpenCV team |
| FFmpeg (`opencv_videoio_ffmpeg4130_64.dll`, do OpenCV đóng gói cho backend videoio) | đi kèm OpenCV 4.13.0 | LGPL-2.1-or-later | FFmpeg developers |

OpenCV kèm theo các thành phần bên thứ ba trong thư mục `3rdparty` của mã nguồn OpenCV
(<https://github.com/opencv/opencv/tree/4.x/3rdparty>). Trong bản phát hành của EduFocus, các
thành phần đó chỉ được dùng qua `OpenCvSharpExtern.dll` và `opencv_videoio_ffmpeg4130_64.dll`.

**Ghi chú LGPL cho FFmpeg:**

- EduFocus không sửa đổi FFmpeg. Thư viện được nạp động dưới dạng DLL riêng, không liên kết tĩnh
  vào `EduFocus.exe`, nên người dùng có thể thay thế bằng phiên bản tương thích.
- Khi publish single-file với `IncludeNativeLibrariesForSelfExtract=true`, các DLL native được giải
  nén vào thư mục tạm của tiến trình (mặc định `%TEMP%\.net\EduFocus\...`) và được nạp từ đó.
- Mã nguồn FFmpeg tương ứng: <https://github.com/FFmpeg/FFmpeg>. Hướng dẫn build mà OpenCV dùng để
  tạo DLL này: <https://github.com/opencv/opencv/tree/4.x/3rdparty/ffmpeg>.
- Toàn văn LGPL-2.1 nằm ở Phụ lục C.

### 1.4 Thành phần Phase 8 (đã triển khai)

Các thành phần dưới đây được phân phối trong desktop, app Android và backend của Phase 8. Phiên bản
chính xác được rà soát lại tại mỗi bản phát hành và cập nhật vào tài liệu này trước khi publish.

| Thành phần | Dùng ở | Giấy phép | Bản quyền |
| --- | --- | --- | --- |
| Microsoft.Maui.Controls | App Android — UI | MIT | .NET Foundation and Contributors |
| CommunityToolkit.Maui | App Android — UI/behaviors | MIT | .NET Foundation and Contributors |
| Xamarin.AndroidX.Biometric | App Android — xác thực sinh trắc học/khóa màn hình cục bộ khi tắt bảo vệ từ xa hoặc yêu cầu Xem nhanh E2EE (`1.1.0.30`) | Apache-2.0 | Microsoft / Android Open Source Project |
| Microsoft.Extensions.Http | Desktop & Mobile — HTTP client cloud | MIT | .NET Foundation and Contributors |
| Lib.Net.Http.WebPush | Backend — mã hóa và gửi Web Push | MIT | Tomasz Pęczek |
| org.unifiedpush.android:connector | App Android — UnifiedPush | Apache-2.0 | UnifiedPush contributors |
| Xamarin.Kotlin.StdLib | App Android — runtime Kotlin | MIT AND Apache-2.0 | Microsoft / JetBrains |
| Xamarin.Google.Crypto.Tink.Android | App Android — mã hóa Web Push | MIT AND Apache-2.0 | Microsoft / Google LLC |
| Microsoft.EntityFrameworkCore.Sqlite | Backend — EF Core provider SQLite | MIT | .NET Foundation and Contributors |
| SQLitePCLRaw.bundle_e_sqlite3 | Backend — SQLite native provider | Apache-2.0 | Eric Sink and contributors |
| SQLite | Backend — cơ sở dữ liệu | Public Domain | SQLite authors |

**Kênh thông báo đẩy WSS và dự phòng UnifiedPush/ntfy:** mặc định ứng dụng phụ huynh kết nối WebSocket
trực tiếp (`WSS /v1/push/stream`) tới backend thông qua `System.Net.WebSockets` của .NET Runtime (không qua
dịch vụ bên thứ ba). Khi máy chủ bật kênh dự phòng Web Push (`Push__Enabled=true`), thông báo đẩy được vận
chuyển qua distributor UnifiedPush (ví dụ ntfy) và Web Push RFC8030/RFC8291 với nội dung mã hóa đầu-cuối;
xem [privacy-notice.md](./docs/privacy-notice.md) §7.1 và [dpia.md](./docs/dpia.md).

**SQLite:** mã nguồn SQLite thuộc phạm vi công cộng (public domain). **SQLitePCLRaw** dùng giấy phép
Apache-2.0; toàn văn nằm ở Phụ lục B. Nguồn:
<https://sqlite.org/copyright.html> và
<https://github.com/ericsink/SQLitePCL.raw/blob/master/LICENSE.txt>.

### 1.5 Mô hình nhận diện đi kèm (`models/`)

Trong bản phát hành chính thức (`release.yml` chạy `fetch-models.ps1 -Destination publish/models`), các tệp
mô hình dưới đây được đóng gói vào thư mục `models/` của MSI và bản ZIP portable để ước lượng trạng thái tập
trung cục bộ trong RAM:

| Tệp | Giấy phép | Bản quyền | Nguồn |
| --- | --- | --- | --- |
| `face_detection_yunet_2023mar.onnx` | MIT | Copyright (c) 2020 Shiqi Yu | OpenCV Zoo — <https://github.com/opencv/opencv_zoo> |
| `face_landmark_with_iris_int8.onnx` (MediaPipe Face Mesh V2 / Attention Mesh 478 landmarks + iris, tầng 2) | Apache-2.0 | Copyright 2019–2023 The MediaPipe Authors (Google LLC) | MediaPipe — <https://github.com/google-ai-edge/mediapipe> (`fernandotonon/QtMeshEditor-facemesh-onnx` rev `32714088ed9830a98df6ee653ad406a3b83ef014`) |
| `haarcascade_frontalface_default.xml`, `haarcascade_eye_tree_eyeglasses.xml` | Apache-2.0 (dữ liệu OpenCV) | OpenCV team | <https://github.com/opencv/opencv/tree/4.x/data/haarcascades> |

**Mật mã học Phase 9 (`Ed25519` & `X25519 + HKDF-SHA256 + AES-256-GCM`):** chữ ký chứng chỉ bản quyền ngoại tuyến
`Ed25519` (RFC 8032) và trao đổi khóa `X25519` (RFC 7748) được cài đặt thuần C# trong `EduFocus.Cloud.Contracts` kết hợp
với `System.Security.Cryptography` (`AesGcm`, `HKDF`, `SHA256`, `HMACSHA256`) của Microsoft .NET Runtime (MIT) và
`AndroidKeyStore` của hệ điều hành Android — không phụ thuộc thư viện mật mã bên thứ ba có giấy phép hạn chế.

## 2. Gói chỉ dùng khi build và kiểm thử (không phân phối)

Các gói sau chỉ xuất hiện trong quá trình build/test, không có trong MSI, ZIP phát hành hoặc thư
mục cài đặt:

| Thành phần | Phiên bản | Giấy phép | Bản quyền |
| --- | --- | --- | --- |
| xunit | 2.9.3 | Apache-2.0 | .NET Foundation and Contributors |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | .NET Foundation and Contributors |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | .NET Foundation and Contributors |
| coverlet.collector | 6.0.4 | MIT | Toni Solarin-Sodara |
| FluentAssertions | 7.2.0 | Apache-2.0 | Dennis Doomen, Jonas Nyrup |

**Vì sao FluentAssertions được ghim ở 7.2.0:** từ phiên bản 8, FluentAssertions dùng Xceed
Community License chỉ cho mục đích phi thương mại. EduFocus là sản phẩm của công ty, nên bốn dự án
test được ghim về 7.2.0 (Apache-2.0). Không nâng FluentAssertions lên 8.x nếu chưa có giấy phép
thương mại.

## 3. Tài sản không phân phối trong gói cài Desktop

Container backend Cloud Relay (`cloud/Dockerfile`, dựa trên `mcr.microsoft.com/dotnet/aspnet:10.0`) và
container trang giới thiệu (`cloud/landing/Dockerfile`, dựa trên `nginxinc/nginx-unprivileged:1.27-alpine`,
BSD-2-Clause) chỉ dùng cho triển khai máy chủ tùy chọn qua Docker Compose, không nằm trong gói MSI/ZIP cài
trên máy tính học sinh hay APK Android.

## 4. Tuân thủ giấy phép

- Toàn bộ thành phần được phân phối chỉ dùng giấy phép MIT, Apache-2.0, BSD-3-Clause,
  LGPL-2.1-or-later hoặc Public Domain. Không có thành phần GPL, AGPL, SSPL hoặc giấy phép chỉ phi
  thương mại trong bản phát hành.
- MIT: kèm thông báo bản quyền và toàn văn giấy phép (Phụ lục A).
- Apache-2.0: kèm toàn văn giấy phép (Phụ lục B) và quyền ghi nhận cho từng thành phần. Kiểm tra
  ngày 2026-10-30 cho thấy các gói Apache-2.0 đang dùng không kèm tệp `NOTICE` riêng; nếu bản cập
  nhật sau có `NOTICE`, nội dung đó phải được bổ sung vào đây.
- BSD-3-Clause: chỉ áp dụng cho SQLCipher (native); kèm toàn văn giấy phép và giữ nguyên thông báo
  bản quyền (Phụ lục D).
- LGPL-2.1-or-later: chỉ áp dụng cho FFmpeg; liên kết động, không sửa đổi, có đường dẫn mã nguồn
  và toàn văn giấy phép (Phụ lục C).
- SQLite được hiến tặng vào public domain, không có nghĩa vụ ghi công.
- Quy trình rà soát: mỗi bản phát hành chạy `dotnet list package --include-transitive`, đối chiếu
  với tài liệu này và xác nhận trong [release-checklist.md](./docs/release-checklist.md). Thay đổi
  thư viện phải cập nhật `THIRD-PARTY-NOTICES.md` trong cùng thay đổi.

Liên hệ về giấy phép: mở báo cáo riêng tư tại
<https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/security/advisories/new>.

---

## Phụ lục A — Giấy phép MIT

Áp dụng cho: Microsoft .NET Runtime, Windows Desktop Runtime, CommunityToolkit.Mvvm,
Microsoft.Data.Sqlite, Microsoft.EntityFrameworkCore, Microsoft.Extensions.*,
Microsoft.ML.OnnxRuntime, QRCoder, System.Management, System.Numerics.Tensors,
System.Security.Cryptography.ProtectedData, Microsoft.NET.Test.Sdk, coverlet.collector,
Lib.Net.Http.WebPush, ZXing.Net.Maui và YuNet (khi được phân phối).

```text
MIT License

Copyright (c) .NET Foundation and Contributors
Copyright (c) Microsoft Corporation
Copyright (c) 2018 Toni Solarin-Sodara
Copyright (c) 2020 Shiqi Yu (YuNet)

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

## Phụ lục B — Apache License 2.0

Áp dụng cho: OpenCvSharp4, OpenCvSharp4.runtime.win, SQLitePCLRaw (bundle/core/lib/provider), OpenCV native, ZXing.Net, xunit, xunit.runner.visualstudio, FluentAssertions 7.2.0 (test-only) và dữ liệu Haar cascade của OpenCV (khi được phân phối).

```text

                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.
```

## Phụ lục C — GNU Lesser General Public License 2.1

Áp dụng cho: FFmpeg (`opencv_videoio_ffmpeg4130_64.dll`) — LGPL-2.1-or-later.

```text
                  GNU LESSER GENERAL PUBLIC LICENSE
                       Version 2.1, February 1999

 Copyright (C) 1991, 1999 Free Software Foundation, Inc.
 <https://fsf.org/>
 Everyone is permitted to copy and distribute verbatim copies
 of this license document, but changing it is not allowed.

[This is the first released version of the Lesser GPL.  It also counts
 as the successor of the GNU Library Public License, version 2, hence
 the version number 2.1.]

                            Preamble

  The licenses for most software are designed to take away your
freedom to share and change it.  By contrast, the GNU General Public
Licenses are intended to guarantee your freedom to share and change
free software--to make sure the software is free for all its users.

  This license, the Lesser General Public License, applies to some
specially designated software packages--typically libraries--of the
Free Software Foundation and other authors who decide to use it.  You
can use it too, but we suggest you first think carefully about whether
this license or the ordinary General Public License is the better
strategy to use in any particular case, based on the explanations below.

  When we speak of free software, we are referring to freedom of use,
not price.  Our General Public Licenses are designed to make sure that
you have the freedom to distribute copies of free software (and charge
for this service if you wish); that you receive source code or can get
it if you want it; that you can change the software and use pieces of
it in new free programs; and that you are informed that you can do
these things.

  To protect your rights, we need to make restrictions that forbid
distributors to deny you these rights or to ask you to surrender these
rights.  These restrictions translate to certain responsibilities for
you if you distribute copies of the library or if you modify it.

  For example, if you distribute copies of the library, whether gratis
or for a fee, you must give the recipients all the rights that we gave
you.  You must make sure that they, too, receive or can get the source
code.  If you link other code with the library, you must provide
complete object files to the recipients, so that they can relink them
with the library after making changes to the library and recompiling
it.  And you must show them these terms so they know their rights.

  We protect your rights with a two-step method: (1) we copyright the
library, and (2) we offer you this license, which gives you legal
permission to copy, distribute and/or modify the library.

  To protect each distributor, we want to make it very clear that
there is no warranty for the free library.  Also, if the library is
modified by someone else and passed on, the recipients should know
that what they have is not the original version, so that the original
author's reputation will not be affected by problems that might be
introduced by others.

  Finally, software patents pose a constant threat to the existence of
any free program.  We wish to make sure that a company cannot
effectively restrict the users of a free program by obtaining a
restrictive license from a patent holder.  Therefore, we insist that
any patent license obtained for a version of the library must be
consistent with the full freedom of use specified in this license.

  Most GNU software, including some libraries, is covered by the
ordinary GNU General Public License.  This license, the GNU Lesser
General Public License, applies to certain designated libraries, and
is quite different from the ordinary General Public License.  We use
this license for certain libraries in order to permit linking those
libraries into non-free programs.

  When a program is linked with a library, whether statically or using
a shared library, the combination of the two is legally speaking a
combined work, a derivative of the original library.  The ordinary
General Public License therefore permits such linking only if the
entire combination fits its criteria of freedom.  The Lesser General
Public License permits more lax criteria for linking other code with
the library.

  We call this license the "Lesser" General Public License because it
does Less to protect the user's freedom than the ordinary General
Public License.  It also provides other free software developers Less
of an advantage over competing non-free programs.  These disadvantages
are the reason we use the ordinary General Public License for many
libraries.  However, the Lesser license provides advantages in certain
special circumstances.

  For example, on rare occasions, there may be a special need to
encourage the widest possible use of a certain library, so that it becomes
a de-facto standard.  To achieve this, non-free programs must be
allowed to use the library.  A more frequent case is that a free
library does the same job as widely used non-free libraries.  In this
case, there is little to gain by limiting the free library to free
software only, so we use the Lesser General Public License.

  In other cases, permission to use a particular library in non-free
programs enables a greater number of people to use a large body of
free software.  For example, permission to use the GNU C Library in
non-free programs enables many more people to use the whole GNU
operating system, as well as its variant, the GNU/Linux operating
system.

  Although the Lesser General Public License is Less protective of the
users' freedom, it does ensure that the user of a program that is
linked with the Library has the freedom and the wherewithal to run
that program using a modified version of the Library.

  The precise terms and conditions for copying, distribution and
modification follow.  Pay close attention to the difference between a
"work based on the library" and a "work that uses the library".  The
former contains code derived from the library, whereas the latter must
be combined with the library in order to run.

                  GNU LESSER GENERAL PUBLIC LICENSE
   TERMS AND CONDITIONS FOR COPYING, DISTRIBUTION AND MODIFICATION

  0. This License Agreement applies to any software library or other
program which contains a notice placed by the copyright holder or
other authorized party saying it may be distributed under the terms of
this Lesser General Public License (also called "this License").
Each licensee is addressed as "you".

  A "library" means a collection of software functions and/or data
prepared so as to be conveniently linked with application programs
(which use some of those functions and data) to form executables.

  The "Library", below, refers to any such software library or work
which has been distributed under these terms.  A "work based on the
Library" means either the Library or any derivative work under
copyright law: that is to say, a work containing the Library or a
portion of it, either verbatim or with modifications and/or translated
straightforwardly into another language.  (Hereinafter, translation is
included without limitation in the term "modification".)

  "Source code" for a work means the preferred form of the work for
making modifications to it.  For a library, complete source code means
all the source code for all modules it contains, plus any associated
interface definition files, plus the scripts used to control compilation
and installation of the library.

  Activities other than copying, distribution and modification are not
covered by this License; they are outside its scope.  The act of
running a program using the Library is not restricted, and output from
such a program is covered only if its contents constitute a work based
on the Library (independent of the use of the Library in a tool for
writing it).  Whether that is true depends on what the Library does
and what the program that uses the Library does.

  1. You may copy and distribute verbatim copies of the Library's
complete source code as you receive it, in any medium, provided that
you conspicuously and appropriately publish on each copy an
appropriate copyright notice and disclaimer of warranty; keep intact
all the notices that refer to this License and to the absence of any
warranty; and distribute a copy of this License along with the
Library.

  You may charge a fee for the physical act of transferring a copy,
and you may at your option offer warranty protection in exchange for a
fee.

  2. You may modify your copy or copies of the Library or any portion
of it, thus forming a work based on the Library, and copy and
distribute such modifications or work under the terms of Section 1
above, provided that you also meet all of these conditions:

    a) The modified work must itself be a software library.

    b) You must cause the files modified to carry prominent notices
    stating that you changed the files and the date of any change.

    c) You must cause the whole of the work to be licensed at no
    charge to all third parties under the terms of this License.

    d) If a facility in the modified Library refers to a function or a
    table of data to be supplied by an application program that uses
    the facility, other than as an argument passed when the facility
    is invoked, then you must make a good faith effort to ensure that,
    in the event an application does not supply such function or
    table, the facility still operates, and performs whatever part of
    its purpose remains meaningful.

    (For example, a function in a library to compute square roots has
    a purpose that is entirely well-defined independent of the
    application.  Therefore, Subsection 2d requires that any
    application-supplied function or table used by this function must
    be optional: if the application does not supply it, the square
    root function must still compute square roots.)

These requirements apply to the modified work as a whole.  If
identifiable sections of that work are not derived from the Library,
and can be reasonably considered independent and separate works in
themselves, then this License, and its terms, do not apply to those
sections when you distribute them as separate works.  But when you
distribute the same sections as part of a whole which is a work based
on the Library, the distribution of the whole must be on the terms of
this License, whose permissions for other licensees extend to the
entire whole, and thus to each and every part regardless of who wrote
it.

Thus, it is not the intent of this section to claim rights or contest
your rights to work written entirely by you; rather, the intent is to
exercise the right to control the distribution of derivative or
collective works based on the Library.

In addition, mere aggregation of another work not based on the Library
with the Library (or with a work based on the Library) on a volume of
a storage or distribution medium does not bring the other work under
the scope of this License.

  3. You may opt to apply the terms of the ordinary GNU General Public
License instead of this License to a given copy of the Library.  To do
this, you must alter all the notices that refer to this License, so
that they refer to the ordinary GNU General Public License, version 2,
instead of to this License.  (If a newer version than version 2 of the
ordinary GNU General Public License has appeared, then you can specify
that version instead if you wish.)  Do not make any other change in
these notices.

  Once this change is made in a given copy, it is irreversible for
that copy, so the ordinary GNU General Public License applies to all
subsequent copies and derivative works made from that copy.

  This option is useful when you wish to copy part of the code of
the Library into a program that is not a library.

  4. You may copy and distribute the Library (or a portion or
derivative of it, under Section 2) in object code or executable form
under the terms of Sections 1 and 2 above provided that you accompany
it with the complete corresponding machine-readable source code, which
must be distributed under the terms of Sections 1 and 2 above on a
medium customarily used for software interchange.

  If distribution of object code is made by offering access to copy
from a designated place, then offering equivalent access to copy the
source code from the same place satisfies the requirement to
distribute the source code, even though third parties are not
compelled to copy the source along with the object code.

  5. A program that contains no derivative of any portion of the
Library, but is designed to work with the Library by being compiled or
linked with it, is called a "work that uses the Library".  Such a
work, in isolation, is not a derivative work of the Library, and
therefore falls outside the scope of this License.

  However, linking a "work that uses the Library" with the Library
creates an executable that is a derivative of the Library (because it
contains portions of the Library), rather than a "work that uses the
library".  The executable is therefore covered by this License.
Section 6 states terms for distribution of such executables.

  When a "work that uses the Library" uses material from a header file
that is part of the Library, the object code for the work may be a
derivative work of the Library even though the source code is not.
Whether this is true is especially significant if the work can be
linked without the Library, or if the work is itself a library.  The
threshold for this to be true is not precisely defined by law.

  If such an object file uses only numerical parameters, data
structure layouts and accessors, and small macros and small inline
functions (ten lines or less in length), then the use of the object
file is unrestricted, regardless of whether it is legally a derivative
work.  (Executables containing this object code plus portions of the
Library will still fall under Section 6.)

  Otherwise, if the work is a derivative of the Library, you may
distribute the object code for the work under the terms of Section 6.
Any executables containing that work also fall under Section 6,
whether or not they are linked directly with the Library itself.

  6. As an exception to the Sections above, you may also combine or
link a "work that uses the Library" with the Library to produce a
work containing portions of the Library, and distribute that work
under terms of your choice, provided that the terms permit
modification of the work for the customer's own use and reverse
engineering for debugging such modifications.

  You must give prominent notice with each copy of the work that the
Library is used in it and that the Library and its use are covered by
this License.  You must supply a copy of this License.  If the work
during execution displays copyright notices, you must include the
copyright notice for the Library among them, as well as a reference
directing the user to the copy of this License.  Also, you must do one
of these things:

    a) Accompany the work with the complete corresponding
    machine-readable source code for the Library including whatever
    changes were used in the work (which must be distributed under
    Sections 1 and 2 above); and, if the work is an executable linked
    with the Library, with the complete machine-readable "work that
    uses the Library", as object code and/or source code, so that the
    user can modify the Library and then relink to produce a modified
    executable containing the modified Library.  (It is understood
    that the user who changes the contents of definitions files in the
    Library will not necessarily be able to recompile the application
    to use the modified definitions.)

    b) Use a suitable shared library mechanism for linking with the
    Library.  A suitable mechanism is one that (1) uses at run time a
    copy of the library already present on the user's computer system,
    rather than copying library functions into the executable, and (2)
    will operate properly with a modified version of the library, if
    the user installs one, as long as the modified version is
    interface-compatible with the version that the work was made with.

    c) Accompany the work with a written offer, valid for at
    least three years, to give the same user the materials
    specified in Subsection 6a, above, for a charge no more
    than the cost of performing this distribution.

    d) If distribution of the work is made by offering access to copy
    from a designated place, offer equivalent access to copy the above
    specified materials from the same place.

    e) Verify that the user has already received a copy of these
    materials or that you have already sent this user a copy.

  For an executable, the required form of the "work that uses the
Library" must include any data and utility programs needed for
reproducing the executable from it.  However, as a special exception,
the materials to be distributed need not include anything that is
normally distributed (in either source or binary form) with the major
components (compiler, kernel, and so on) of the operating system on
which the executable runs, unless that component itself accompanies
the executable.

  It may happen that this requirement contradicts the license
restrictions of other proprietary libraries that do not normally
accompany the operating system.  Such a contradiction means you cannot
use both them and the Library together in an executable that you
distribute.

  7. You may place library facilities that are a work based on the
Library side-by-side in a single library together with other library
facilities not covered by this License, and distribute such a combined
library, provided that the separate distribution of the work based on
the Library and of the other library facilities is otherwise
permitted, and provided that you do these two things:

    a) Accompany the combined library with a copy of the same work
    based on the Library, uncombined with any other library
    facilities.  This must be distributed under the terms of the
    Sections above.

    b) Give prominent notice with the combined library of the fact
    that part of it is a work based on the Library, and explaining
    where to find the accompanying uncombined form of the same work.

  8. You may not copy, modify, sublicense, link with, or distribute
the Library except as expressly provided under this License.  Any
attempt otherwise to copy, modify, sublicense, link with, or
distribute the Library is void, and will automatically terminate your
rights under this License.  However, parties who have received copies,
or rights, from you under this License will not have their licenses
terminated so long as such parties remain in full compliance.

  9. You are not required to accept this License, since you have not
signed it.  However, nothing else grants you permission to modify or
distribute the Library or its derivative works.  These actions are
prohibited by law if you do not accept this License.  Therefore, by
modifying or distributing the Library (or any work based on the
Library), you indicate your acceptance of this License to do so, and
all its terms and conditions for copying, distributing or modifying
the Library or works based on it.

  10. Each time you redistribute the Library (or any work based on the
Library), the recipient automatically receives a license from the
original licensor to copy, distribute, link with or modify the Library
subject to these terms and conditions.  You may not impose any further
restrictions on the recipients' exercise of the rights granted herein.
You are not responsible for enforcing compliance by third parties with
this License.

  11. If, as a consequence of a court judgment or allegation of patent
infringement or for any other reason (not limited to patent issues),
conditions are imposed on you (whether by court order, agreement or
otherwise) that contradict the conditions of this License, they do not
excuse you from the conditions of this License.  If you cannot
distribute so as to satisfy simultaneously your obligations under this
License and any other pertinent obligations, then as a consequence you
may not distribute the Library at all.  For example, if a patent
license would not permit royalty-free redistribution of the Library by
all those who receive copies directly or indirectly through you, then
the only way you could satisfy both it and this License would be to
refrain entirely from distribution of the Library.

If any portion of this section is held invalid or unenforceable under any
particular circumstance, the balance of the section is intended to apply,
and the section as a whole is intended to apply in other circumstances.

It is not the purpose of this section to induce you to infringe any
patents or other property right claims or to contest validity of any
such claims; this section has the sole purpose of protecting the
integrity of the free software distribution system which is
implemented by public license practices.  Many people have made
generous contributions to the wide range of software distributed
through that system in reliance on consistent application of that
system; it is up to the author/donor to decide if he or she is willing
to distribute software through any other system and a licensee cannot
impose that choice.

This section is intended to make thoroughly clear what is believed to
be a consequence of the rest of this License.

  12. If the distribution and/or use of the Library is restricted in
certain countries either by patents or by copyrighted interfaces, the
original copyright holder who places the Library under this License may add
an explicit geographical distribution limitation excluding those countries,
so that distribution is permitted only in or among countries not thus
excluded.  In such case, this License incorporates the limitation as if
written in the body of this License.

  13. The Free Software Foundation may publish revised and/or new
versions of the Lesser General Public License from time to time.
Such new versions will be similar in spirit to the present version,
but may differ in detail to address new problems or concerns.

Each version is given a distinguishing version number.  If the Library
specifies a version number of this License which applies to it and
"any later version", you have the option of following the terms and
conditions either of that version or of any later version published by
the Free Software Foundation.  If the Library does not specify a
license version number, you may choose any version ever published by
the Free Software Foundation.

  14. If you wish to incorporate parts of the Library into other free
programs whose distribution conditions are incompatible with these,
write to the author to ask for permission.  For software which is
copyrighted by the Free Software Foundation, write to the Free
Software Foundation; we sometimes make exceptions for this.  Our
decision will be guided by the two goals of preserving the free status
of all derivatives of our free software and of promoting the sharing
and reuse of software generally.

                            NO WARRANTY

  15. BECAUSE THE LIBRARY IS LICENSED FREE OF CHARGE, THERE IS NO
WARRANTY FOR THE LIBRARY, TO THE EXTENT PERMITTED BY APPLICABLE LAW.
EXCEPT WHEN OTHERWISE STATED IN WRITING THE COPYRIGHT HOLDERS AND/OR
OTHER PARTIES PROVIDE THE LIBRARY "AS IS" WITHOUT WARRANTY OF ANY
KIND, EITHER EXPRESSED OR IMPLIED, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR
PURPOSE.  THE ENTIRE RISK AS TO THE QUALITY AND PERFORMANCE OF THE
LIBRARY IS WITH YOU.  SHOULD THE LIBRARY PROVE DEFECTIVE, YOU ASSUME
THE COST OF ALL NECESSARY SERVICING, REPAIR OR CORRECTION.

  16. IN NO EVENT UNLESS REQUIRED BY APPLICABLE LAW OR AGREED TO IN
WRITING WILL ANY COPYRIGHT HOLDER, OR ANY OTHER PARTY WHO MAY MODIFY
AND/OR REDISTRIBUTE THE LIBRARY AS PERMITTED ABOVE, BE LIABLE TO YOU
FOR DAMAGES, INCLUDING ANY GENERAL, SPECIAL, INCIDENTAL OR
CONSEQUENTIAL DAMAGES ARISING OUT OF THE USE OR INABILITY TO USE THE
LIBRARY (INCLUDING BUT NOT LIMITED TO LOSS OF DATA OR DATA BEING
RENDERED INACCURATE OR LOSSES SUSTAINED BY YOU OR THIRD PARTIES OR A
FAILURE OF THE LIBRARY TO OPERATE WITH ANY OTHER SOFTWARE), EVEN IF
SUCH HOLDER OR OTHER PARTY HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH
DAMAGES.

                     END OF TERMS AND CONDITIONS

           How to Apply These Terms to Your New Libraries

  If you develop a new library, and you want it to be of the greatest
possible use to the public, we recommend making it free software that
everyone can redistribute and change.  You can do so by permitting
redistribution under these terms (or, alternatively, under the terms of the
ordinary General Public License).

  To apply these terms, attach the following notices to the library.  It is
safest to attach them to the start of each source file to most effectively
convey the exclusion of warranty; and each file should have at least the
"copyright" line and a pointer to where the full notice is found.

    <one line to give the library's name and a brief idea of what it does.>
    Copyright (C) <year>  <name of author>

    This library is free software; you can redistribute it and/or
    modify it under the terms of the GNU Lesser General Public
    License as published by the Free Software Foundation; either
    version 2.1 of the License, or (at your option) any later version.

    This library is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
    Lesser General Public License for more details.

    You should have received a copy of the GNU Lesser General Public
    License along with this library; if not, see <https://www.gnu.org/licenses/>.

Also add information on how to contact you by electronic and paper mail.

You should also get your employer (if you work as a programmer) or your
school, if any, to sign a "copyright disclaimer" for the library, if
necessary.  Here is a sample; alter the names:

  Yoyodyne, Inc., hereby disclaims all copyright interest in the
  library `Frob' (a library for tweaking knobs) written by James Random Hacker.

  <signature of Moe Ghoul>, 1 April 1990
  Moe Ghoul, President of Vice

That's all there is to it!
```

## Phụ lục D — BSD 3-Clause License

Áp dụng cho: SQLCipher (`e_sqlcipher.dll`) — BSD-3-Clause, Copyright (c) ZETETIC LLC.

```text
Copyright (c) 2025, ZETETIC LLC
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:
    * Redistributions of source code must retain the above copyright
      notice, this list of conditions and the following disclaimer.
    * Redistributions in binary form must reproduce the above copyright
      notice, this list of conditions and the following disclaimer in the
      documentation and/or other materials provided with the distribution.
    * Neither the name of the ZETETIC LLC nor the
      names of its contributors may be used to endorse or promote products
      derived from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY ZETETIC LLC ''AS IS'' AND ANY
EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL ZETETIC LLC BE LIABLE FOR ANY
DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## Phụ lục E — Nguồn tham chiếu và thông báo bổ sung

- .NET runtime: <https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT>
- ONNX Runtime: <https://github.com/microsoft/onnxruntime/blob/main/ThirdPartyNotices.txt>
- OpenCV: <https://github.com/opencv/opencv/blob/4.x/LICENSE> và <https://github.com/opencv/opencv/tree/4.x/3rdparty>
- OpenCvSharp: <https://github.com/shimat/opencvsharp/blob/4.13.0.20260627/LICENSE>
- SQLitePCLRaw: <https://github.com/ericsink/SQLitePCL.raw/blob/master/LICENSE.txt>
- SQLCipher: <https://github.com/sqlcipher/sqlcipher/blob/master/LICENSE.md>
- SQLite: <https://sqlite.org/copyright.html>
- FFmpeg: <https://github.com/FFmpeg/FFmpeg> và <https://ffmpeg.org/legal.html>
- xunit: <https://github.com/xunit/xunit/blob/main/LICENSE>
- FluentAssertions: <https://github.com/fluentassertions/fluentassertions/blob/7.2.0/LICENSE>
- YuNet / OpenCV Zoo: <https://github.com/opencv/opencv_zoo/tree/main/models/face_detection_yunet>
- QRCoder: <https://github.com/codebude/QRCoder/blob/master/LICENSE.txt>
- ZXing.Net.Maui: <https://github.com/Redth/ZXing.Net.Maui/blob/master/LICENSE>
- ZXing.Net: <https://github.com/micjahn/ZXing.Net/blob/master/COPYING>
- CommunityToolkit.Maui: <https://github.com/CommunityToolkit/Maui/blob/main/LICENSE>
- Lib.Net.Http.WebPush: <https://github.com/tpeczek/Lib.Net.Http.WebPush/blob/main/LICENSE>
- UnifiedPush Android connector: <https://codeberg.org/UnifiedPush/android-connector/src/branch/main/LICENSE>
- Kotlin stdlib: <https://github.com/JetBrains/kotlin/blob/master/license/LICENSE.txt>
- Tink: <https://github.com/tink-crypto/tink-java/blob/main/LICENSE>
- SQLitePCLRaw: <https://github.com/ericsink/SQLitePCL.raw/blob/master/LICENSE.txt>
- SQLite: <https://sqlite.org/copyright.html>

Các tệp thông báo gốc của Microsoft (`.NET` và `ONNX Runtime`) chứa thêm ghi công cho các thành
phần bên thứ ba mà Microsoft phân phối kèm; chúng được dẫn chiếu thay vì sao chép toàn bộ do kích
thước lớn và thay đổi theo phiên bản runtime.
