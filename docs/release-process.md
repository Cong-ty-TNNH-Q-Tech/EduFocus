# EduFocus — Quy trình phát hành

Tài liệu mô tả cách tạo bản phát hành từ tag: build, test, ký số, đóng gói MSI,
tạo checksum và công bố GitHub Release. Workflow nằm ở
[`.github/workflows/release.yml`](../.github/workflows/release.yml).

Tham chiếu: [installer.md](./installer.md), [SECURITY.md](../SECURITY.md),
[CHANGELOG.md](../CHANGELOG.md), [CONTRIBUTING.md](../CONTRIBUTING.md).

---

## 1. Versioning

EduFocus dùng [Semantic Versioning](https://semver.org/spec/v2.0.0.html). **Tag là nguồn
sự thật duy nhất** cho version của bản phát hành:

| Hạng mục | Giá trị | Ví dụ |
|---|---|---|
| Tag | `v<major>.<minor>.<patch>[-prerelease]` | `v2.0.0`, `v2.0.0-rc.1` |
| `ProductVersion` / `InformationalVersion` | full SemVer từ tag | `2.0.0-rc.1` |
| `AssemblyVersion` (CLR) | phần số 4 thành phần `major.minor.patch.0` | `2.0.0.0` |
| `FileVersion` (Win32) | phần số `major.minor.patch` | `2.0.0` |
| MSI `ProductVersion` | phần số `major.minor.patch` | `2.0.0` |
| GitHub Release | prerelease khi version có dấu `-` | `v2.0.0-rc.1` → prerelease |

`release.yml` truyền version vào `dotnet publish` và `installer/Build-Installer.ps1`,
sau đó kiểm tra lại `ProductVersion`/`FileVersion` của `EduFocus.exe` và `ProductVersion`
của MSI. Nếu một giá trị lệch với tag, job fail trước khi phát hành.

**CHANGELOG là bắt buộc.** Section của version phải tồn tại và có mục
`### Breaking changes` (ghi "Không có" nếu không phá vỡ tương thích):

```markdown
## [2.0.0] - 2026-11-01
...
### Breaking changes
- ...
```

Workflow chấp nhận cả heading `## [Unreleased] — EduFocus 2.0.0 (ngày)` để hỗ trợ
giai đoạn chưa chốt ngày phát hành. Release notes lấy nguyên section này, thêm yêu cầu
hệ thống và hướng dẫn xác minh từ `installer/release-notes-footer.md`.

---

## 2. Kích hoạt workflow

### Phát hành thật bằng tag

```bash
git tag v2.0.0
git push origin v2.0.0
```

Tag khớp `v*.*.*` sẽ chạy job **Build, test and package**, sau đó job
**Publish GitHub Release** tạo release (prerelease nếu tag có hậu tố).

### Dry run trên branch thử nghiệm

Vào **Actions → Release → Run workflow**, chọn branch, nhập `version` và giữ
`dry_run = true`. Hoặc dùng `gh`:

```bash
gh workflow run release.yml --ref <branch> -f version=2.0.0-rc.1 -f dry_run=true
gh run watch
```

Dry run chạy đầy đủ build/test/ký/đóng gói/checksum và upload artifact, nhưng **không**
tạo release và **không** tạo tag. Tải artifact trong trang run để kiểm tra.

> `dry_run = false` từ `workflow_dispatch` sẽ tạo tag `v<version>` đúng tại commit vừa build
> (`target_commitish = ${{ github.sha }}`), và sẽ fail ngay nếu tag `v<version>` đã tồn tại nhưng
> trỏ sang commit SHA khác. Chỉ dùng khi thật sự muốn phát hành; quy trình chuẩn vẫn là push tag.

---

## 3. Workflow làm gì

### Job `build` — quyền `contents: read`

1. Checkout với `persist-credentials: false` (không lưu token vào git config).
2. Cài .NET 10 và cache NuGet theo `*.csproj` + `.config/dotnet-tools.json`.
3. Xác thực SemVer, tính `version`/`numeric`/`tag`/`dry_run` và (khi `dry_run = false`) kiểm tra tag `v<version>` chưa trỏ sang commit SHA khác.
4. Tạo release notes từ CHANGELOG; fail sớm nếu thiếu section hoặc `### Breaking changes`.
5. `dotnet tool restore`, restore, build Release và chạy toàn bộ test của giải pháp desktop `EduFocus.slnx` (tệp TRX được upload thành artifact `edufocus-release-test-results`; bộ test Mobile chạy trong `mobile-ci.yml` / `mobile-release.yml` và bộ test Cloud Relay chạy trong `cloud-ci.yml`).
6. Publish self-contained single-file `win-x64` cho `EduFocus.exe` và `EduFocus.Service.exe`; xóa `*.pdb`/`*.lib`.
7. Kiểm tra `ProductVersion`/`FileVersion` trong cả hai executable khớp tag.
8. Ký `EduFocus.exe` và `EduFocus.Service.exe` nếu có chứng chỉ (xem §4).
9. Build MSI bằng WiX 4.0.6 + `WixToolset.UI.wixext`/`WixToolset.Util.wixext`;
   `Build-Installer.ps1` quét payload để chặn secret/runtime data. Kiểm tra
   `ProductVersion` của MSI bằng Windows Installer COM.
10. Ký MSI nếu exe đã được ký.
11. Tạo portable ZIP (gồm cả `EduFocus.Service.exe`, nhưng chạy portable không có service row/marker
    nên app chạy standalone với watchdog) và sao chép hướng dẫn `install-guide.md`.
12. Tạo `SHA256SUMS.txt` (ASCII, LF) cho MSI/portable ZIP/install guide và đọc
    lại để xác minh hash.
13. Quét toàn workspace: fail nếu còn `.pfx/.p12/.snk/.key/.pem/.cer/.crt`, file secret
    hoặc dữ liệu runtime `.db/.log/.bak/.tmp`.
14. Upload artifact `edufocus-release-<version>` gồm MSI, portable ZIP, install guide,
    `SHA256SUMS.txt` và release notes; ghi GitHub Actions summary.

### Job `release` — quyền `contents: write`

Chỉ chạy khi `dry_run = false`. Job không checkout source, chỉ tải artifact `edufocus-release-<version>` của job
`build` qua `actions/download-artifact`, xác minh lại tag `v<version>` (nếu đã có) trỏ đúng SHA vừa build, rồi tạo GitHub Release với:

- tag `v<version>` ghim `target_commitish` đúng commit SHA của job `build` và tên `EduFocus v<version>`;
- body lấy từ release notes đã tạo;
- đính kèm MSI, portable ZIP, hướng dẫn cài đặt và `SHA256SUMS.txt`.

Quyền `contents: write` chỉ tồn tại ở job này; mọi bước build/test/ký chạy với
`contents: read`. Không step nào echo secret hay token.

---

## 4. Code signing

### 4.1. Cấu hình một lần

Cần chứng chỉ **code signing** (code-signing EKU) dạng PFX exportable. Với EV token
phần cứng, cần dịch vụ ký cloud — ngoài phạm vi hiện tại (mua chứng chỉ cũng ngoài phạm vi).

Thêm hai repository secret:

| Secret | Nội dung |
|---|---|
| `CODESIGN_PFX_BASE64` | nội dung PFX mã hóa base64 |
| `CODESIGN_PFX_PASSWORD` | mật khẩu PFX |

```powershell
# Chỉ chạy trên máy tin cậy; không commit file PFX.
[Convert]::ToBase64String([IO.File]::ReadAllBytes("EduFocus-codesign.pfx")) |
  Set-Clipboard

gh secret set CODESIGN_PFX_BASE64 --repo Cong-ty-TNNH-Q-Tech/EduFocus
gh secret set CODESIGN_PFX_PASSWORD --repo Cong-ty-TNNH-Q-Tech/EduFocus
```

Khi phát hành chính thức (push tag `v*` hoặc chạy `workflow_dispatch` với `dry_run = false`),
`release.yml` **bắt buộc ký số** (job fail ngay nếu thiếu hoặc sai secret `CODESIGN_PFX_BASE64` /
`CODESIGN_PFX_PASSWORD`). Riêng chế độ `dry_run = true` trên nhánh thử nghiệm cho phép chạy không chứng
chỉ trừ khi đặt repository variable `REQUIRE_CODE_SIGNING = true`.

Để phát hành **prerelease demo** khi chưa có chứng chỉ, đặt repository variable
`ALLOW_UNSIGNED_PRERELEASE = true`. Workflow chỉ bỏ yêu cầu ký khi version có hậu tố prerelease
(ví dụ `2.7.0-rc.2`) và tự chèn cảnh báo unsigned vào release notes; bản final không có hậu tố vẫn
**fail-closed**. Cùng variable này cũng cho phép thiếu `LICENSE_PINNED_PUBLIC_KEY_BASE64` ở bản
prerelease demo (license lease bị tắt fail-closed trên client); bản final vẫn bắt buộc khóa production.
`REQUIRE_CODE_SIGNING = true` luôn được ưu tiên và ghi đè ngoại lệ này. Gỡ variable
ngay khi đã cấu hình chứng chỉ.

### 4.2. Cách workflow ký

`installer/Sign-Artifacts.ps1`:

1. Giải mã PFX vào file tạm trong `%TEMP%` của runner.
2. Import vào `Cert:\CurrentUser\My`, chọn certificate có private key.
3. Gọi `signtool sign /sha1 <thumbprint> /fd SHA256 /td SHA256 /tr <timestamp>`
   — mật khẩu PFX **không** xuất hiện trên command line.
4. Gọi `signtool verify /pa /v` cho từng file; sai chữ ký làm job fail.
5. Trong `finally`: xóa file PFX tạm và certificate vừa import (không đụng certificate
   có sẵn trên runner).

Timestamp server mặc định là `http://timestamp.digicert.com` để chữ ký còn hiệu lực sau
khi certificate hết hạn. Với bản final (tag `v*.*.*` không có hậu tố hoặc `dry_run = false`),
thiếu chứng chỉ ký số làm job dừng ngay lập tức (`fail-closed`). Chỉ khi chạy thử nghiệm `dry_run = true`
hoặc tag prerelease có `ALLOW_UNSIGNED_PRERELEASE = true` (và không bật `REQUIRE_CODE_SIGNING = true`)
script mới cảnh báo, trả `false`, ghi summary `Code signed: false` và chèn cảnh báo vào release notes.
Bước publish cũng tự trích xuất SHA-256 thumbprint và SPKI SHA-256 từ chứng chỉ ký
(kết hợp với `vars.UPDATER_PINNED_THUMBPRINTS` / `vars.UPDATER_PINNED_SPKI_SHA256`) để nhúng vào
`AssemblyMetadata` phục vụ trình cập nhật tự động (§4.4).

### 4.3. Xác minh

```powershell
Get-AuthenticodeSignature .\EduFocus-2.0.0-win-x64.msi |
  Format-List Status, StatusMessage, SignerCertificate

# Kiểm tra cả service exe sau khi giải nén portable ZIP (nếu dùng bản portable):
Get-AuthenticodeSignature .\publish\EduFocus.Service.exe |
  Format-List Status, StatusMessage
```

`Status` phải là `Valid` khi bản phát hành được ký. Có thể dùng `signtool verify /pa /v <file>`
nếu có Windows SDK. Nếu bản phát hành unsigned (chưa cấu hình chứng chỉ), chỉ cài khi hash khớp
và tải từ release chính thức. Nếu chữ ký có nhưng `Status` khác `Valid`, không cài đặt và báo cáo
theo [SECURITY.md](../SECURITY.md).

Khi xoay vòng certificate: cập nhật hai secret, giữ `REQUIRE_CODE_SIGNING = true`;
nếu dùng ghim thumbprint/SPKI tĩnh, phát hành một bản cầu nối chứa **cả hai** mã SPKI/thumbprint
(chứng chỉ cũ và chứng chỉ mới) trong `AssemblyMetadata` (`UpdaterPinnedSpkiSha256` /
`UpdaterPinnedThumbprints`) trước khi ngừng dùng chứng chỉ cũ.

### 4.4. Chuỗi tin cậy của trình cập nhật tự động (Updater Trust Chain)

`UpdaterService` trên máy người dùng xác minh tuần tự **5 lớp** trước khi gọi `msiexec.exe`:

1. **Allowlist nguồn tải & chống redirect sang miền lạ:** chỉ chấp nhận HTTPS thuộc
   `github.com`, `api.github.com`, `objects.githubusercontent.com`,
   `release-assets.githubusercontent.com` (tối đa 5 bước redirect, kiểm tra lại mỗi hop,
   giới hạn 250 MB cho MSI và 1 MB cho manifest).
2. **Chỉ nhận gói `.msi` & bắt buộc `SHA256SUMS.txt`:** từ chối bản phát hành thiếu
   `SHA256SUMS.txt` hoặc có hash SHA-256 không khớp với file MSI vừa tải.
3. **Kiểm tra chuỗi chứng chỉ & thu hồi (Revocation):** gọi `WinVerifyTrust` với
   `WTD_REVOKE_WHOLECHAIN` và `WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT | WTD_SAFER_FLAG`.
   Chứng chỉ bị thu hồi (`CERT_E_REVOKED`/`CRYPT_E_REVOKED`), hết hạn không có timestamp hợp lệ
   (`CERT_E_EXPIRED`) hoặc không truy vấn được CRL/OCSP (`CRYPT_E_REVOCATION_OFFLINE` theo chính
   sách mặc định fail-closed) đều bị chặn trước khi cài.
4. **Ghim nhà phát hành (Publisher/Signer Pinning):** trích xuất chứng chỉ ký lá qua
   `CryptQueryObject`, đối chiếu SHA-256 SPKI (khóa công khai) và SHA-256/SHA-1 thumbprint với:
   - danh sách pin cấu hình qua `AssemblyMetadata` (`UpdaterPinnedSpkiSha256`,
     `UpdaterPinnedThumbprints`), và
   - chữ ký hiện tại của `EduFocus.exe` cùng `EduFocus.Service.exe` đang cài trên máy
     (yêu cầu app EXE, service EXE và gói MSI mới phải thống nhất cùng nhà phát hành).
   Nếu bản cài không có pin cấu hình và cũng không có chữ ký gốc để đối chiếu, trình cập nhật
   tự động từ chối chạy (fail-closed) và yêu cầu phụ huynh tải thủ công.
5. **Minh bạch lỗi kiểm tra cập nhật:** lỗi mạng, timeout, HTTP 403/429 hoặc phản hồi hỏng từ
   GitHub Releases luôn được ghi log cảnh báo và hiển thị rõ trên giao diện thay vì báo sai là
   "Đang dùng phiên bản mới nhất".

---

## 5. Checksum SHA-256

`SHA256SUMS.txt` có dạng `hash  filename`, mã hóa ASCII, xuống dòng LF để dùng được với
`sha256sum`:

```text
9f2c...  EduFocus-2.0.0-win-x64.msi
4a71...  EduFocus-2.0.0-win-x64-portable.zip
d1e4...  EduFocus-2.0.0-install-guide.md
```

```powershell
Get-FileHash .\EduFocus-2.0.0-win-x64.msi -Algorithm SHA256
certutil -hashfile .\EduFocus-2.0.0-win-x64.msi SHA256
```

```bash
sha256sum -c SHA256SUMS.txt
```

Hash khớp chưa đủ nếu bản phát hành được ký: kiểm tra thêm chữ ký theo §4.3.

---

## 6. Dry run và release checklist

### Dry run

1. Push branch thử nghiệm (không cần tag).
2. Chạy `workflow_dispatch` với `dry_run = true` và version dự kiến.
3. Kiểm tra: job xanh, test pass, version trong tên file/exe/MSI đúng, `SHA256SUMS.txt`
   khớp, chữ ký `Valid` (nếu đã cấu hình chứng chỉ), artifact đầy đủ.
4. Chỉ khi dry run đạt mới push tag thật.

### Checklist trước khi push tag

- [ ] Section CHANGELOG cho version có `### Breaking changes`.
- [ ] `dotnet test EduFocus.slnx --configuration Release` pass ở máy local/CI.
- [ ] Dry run trên branch thử nghiệm thành công.
- [ ] Secret ký số đã cấu hình và `REQUIRE_CODE_SIGNING = true` (nếu chính thức).
- [ ] Tag đúng SemVer và khớp section CHANGELOG.
- [ ] Đã chạy checklist máy sạch trong [installer.md](./installer.md) §7.
- [ ] Đã chạy checklist E2E bảo mật/quyền riêng tư trong
      [security-e2e-checklist.md](./security-e2e-checklist.md) §4; không còn P0/P1 mở.
- [ ] Đã chạy bộ đo hiệu năng tự động
      (`PerformanceBudgetTests`, `BlockPagePerformanceTests`) và soak 8 giờ cho
      Idle/Protection/Attention theo [performance-report.md](./performance-report.md);
      mọi ngưỡng PASS hoặc finding đã được ghi thành issue P1/P2.
- [ ] Đã rà soát đồng bộ tài liệu trước phát hành (`README.md`, `README.en.md`, `mobile/README.md`,
      `cloud/README.md`, `docs/privacy-notice.md`, `docs/dpia.md`, `docs/database_schema.md`,
      `docs/installer.md`): mô tả đúng kênh đẩy WSS trực tiếp + UnifiedPush dự phòng, phạm vi bảng/sự kiện
      Cloud Relay, tính năng ứng dụng phụ huynh (gồm điều khiển bảo vệ từ xa), yêu cầu quyền Administrator
      của giao diện Release và sự khác biệt giữa dev HTTP với production Caddy TLS.
- [ ] [release-checklist.md](./release-checklist.md) đã điền đủ, ký duyệt và được lưu trữ
      cùng gói tải về từ artifact `edufocus-release-<version>` + `edufocus-release-test-results`
      (kèm số đo hiệu năng, soak cục bộ và bằng chứng đã khử dữ liệu nhạy cảm).

### Sau khi release

- [ ] Tải MSI từ GitHub Release trên VM sạch Windows 10 22H2 và Windows 11.
- [ ] Kiểm tra SHA-256 + chữ ký trước khi cài.
- [ ] Cài đặt thành công, bật Protection được, hosts/task hoạt động theo chính sách máy.
- [ ] Nâng cấp từ bản trước giữ DB/settings và không tạo hai bản cài.
- [ ] Gỡ cài đặt không để lại hosts marker, scheduled task hay thư mục runtime.
- [ ] Cập nhật bảng phiên bản hỗ trợ trong [SECURITY.md](../SECURITY.md) khi cần.

> Kiểm thử cài đặt trên VM sạch **không chạy tự động** trong GitHub Actions; đây là
> cổng thủ công bắt buộc trước khi công bố bản chính thức.

---

## 7. Xử lý sự cố

| Triệu chứng | Nguyên nhân thường gặp | Cách xử lý |
|---|---|---|
| `CHANGELOG.md has no section for version` | Chưa thêm/sai tên section | Thêm `## [<version>]` hoặc đặt version vào heading Unreleased |
| `must contain a '### Breaking changes' subsection` | Thiếu mục bắt buộc | Thêm mục, ghi rõ "Không có" nếu không phá vỡ |
| `EduFocus.exe ProductVersion ... does not match` | Tag/`-p:Version` sai | Kiểm tra tag và input `version` |
| `MSI ProductVersion ... does not match` | `-Version` truyền vào installer sai | Giữ `numeric` từ workflow, không tự truyền prerelease |
| `signtool.exe was not found` | Runner thiếu Windows SDK | Dùng `windows-latest` hoặc cài SDK signing tools |
| `Signature verification failed` | Certificate hết hạn/không đúng EKU/timestamp lỗi | Kiểm tra certificate và secret; dry run lại |
| Release job bị skip | `dry_run = true` | Push tag hoặc dispatch với `dry_run = false` |
| `Forbidden certificate, secret or runtime files found` | Có file nhạy cảm trong workspace | Xóa khỏi repo/publish; build lại từ đầu |

---

## 8. Phạm vi

Trong phạm vi issue #41: workflow tag/dry run, versioning, ký số qua GitHub Secrets,
checksum, release notes, quyền tối thiểu và tài liệu quy trình.

Issue #43 bổ sung cổng hiệu năng/độ bền (performance test tự động, soak script, báo cáo
đo trên máy đại diện) và [release-checklist.md](./release-checklist.md) — bản ghi bắt buộc
được ký và lưu cùng artifact trước khi push tag.

Ngoài phạm vi: mua chứng chỉ thương mại, tích hợp EV hardware token/cloud HSM signing (trình cập nhật tự động trong app đã được triển khai và bảo vệ theo chuỗi tin cậy 5 lớp ở §4.4).
