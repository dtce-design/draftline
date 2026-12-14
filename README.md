# Draftline 2D

2D drafting na may ribbon, command line, object snaps, layers, blocks, dimensions, paper-space layouts at AutoLISP. Nagbubukas ng DWG at DXF, nagse-save ng DXF, at nag-e-export ng PDF.

Tatlong paraan para gamitin:
- **Sa browser:** ang GitHub Pages na address ng repository na ito.
- **Windows app:** i-download ang `Draftline-Windows.zip` sa *Releases*, i-unzip, tapos i-double click ang `Install Draftline.cmd`.
- **Microsoft Store:** sundan ang mga hakbang sa ibaba.

Lisensya: GPL-3.0 (tingnan ang `LICENSE`), dahil gumagamit ito ng LibreDWG para sa DWG.

## Laman ng repository

| File | Para saan |
|---|---|
| `src/draftline.html` | Ang source ng buong app |
| `windows/` | Source ng Windows app (`Draftline.exe`, WebView2) at ang installer. Gawin gamit ang `.\windows\build-windows.ps1`, lalabas sa `dist/` |
| `index.html` | Ang app na inilalagay online, gawa ng `build.ps1` mula sa `src/draftline.html` |
| `manifest.webmanifest` | Pangalan, kulay, icons, at mga file na kayang buksan (.dxf, .json, .lsp) |
| `sw.js` | Offline cache, para gumana kahit walang internet |
| `icons/` | Mga icon ng app (192, 512, maskable, favicon) |
| `screenshots/drawing.png` | Screenshot para sa Store listing (1280×800) |
| `privacy.html` | Privacy policy na hinihingi ng Store |
| `libredwg/` | Ang DWG reader (LibreDWG, mga 8 MB), dina-download lang kapag may binuksang DWG |
| `build.ps1` | Gumagawa ulit ng `index.html` mula sa `draftline.html` |
| `serve.ps1` | Maliit na local server para sa pagsubok |

## Bago magsimula

1. Buksan ang `privacy.html` at palitan ang `add your support email here before publishing` ng email na pang-support mo.
2. Kung may binago ka sa `draftline.html`, patakbuhin muna:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```

## Hakbang 1: Ilagay online (HTTPS)

Kailangan ng PWABuilder at ng Store ang isang HTTPS na address. Libre ito sa GitHub Pages:

1. Gumawa ng GitHub account kung wala pa, tapos gumawa ng bagong public repository, halimbawa `draftline`.
2. Ilagay ang **laman** ng folder na ito (hindi ang folder mismo) sa repository. Gamitin ang **GitHub Desktop** o `git`, hindi ang Upload files sa website, para kasama ang nakatagong folder na `.github`.
3. Sa repository, pumunta sa **Settings → Pages**. Sa *Source*, piliin ang **GitHub Actions**. Mula ngayon, kusang mailalagay online ang app tuwing may ipu-push ka sa `main`.
4. Hintayin ng isa hanggang dalawang minuto. Ang address ay magiging `https://USERNAME.github.io/draftline/`.
5. Buksan iyon sa Microsoft Edge. Dapat may lumabas na **App available / Install** sa address bar. Kapag gumana ang install, handa na ito para sa Store.

## Hakbang 2: Developer account at pangalan ng app

1. Pumunta sa **Microsoft Partner Center** (partner.microsoft.com) at mag-sign up bilang developer para sa **Apps and games**. Ikaw lang ang makakagawa nito, dahil kailangan ng sarili mong account at ID.
2. Sa **Apps and games**, i-click ang **New product → MSIX or PWA app**.
3. Mag-reserve ng pangalan, halimbawa **Draftline 2D**. Kung kinuha na, pumili ng iba at gamitin din iyon sa `manifest.webmanifest` (`name`).
4. Pumunta sa **Product management → Product identity** ng app at kopyahin ang tatlong ito:
   - **Package/Identity/Name**
   - **Package/Identity/Publisher** (nagsisimula sa `CN=`)
   - **Package/Properties/PublisherDisplayName**

## Hakbang 3: Kunin ang package

Sariling Windows app na ang nasa Store (`Draftline.exe`). Kasama na rito ang lahat ng file, kaya gumagana ito nang walang internet.

1. Taasan ang `APPVER` sa `src/draftline.html`, patakbuhin ang `build.ps1`, tapos i-push.
2. Sa GitHub, buksan ang **Actions → Windows app** at ang pinakabagong run.
3. I-download ang **Draftline-Windows** sa *Artifacts*. Nandoon ang `Draftline2D_<version>_x64.msix`.

Hindi pa ito pirmado, kaya hindi ito mai-install nang diretso. Ang Store ang pipirma.

## Hakbang 4: I-submit sa Store

Sa Partner Center, buksan ang app at i-click ang **Start your submission**:

1. **Pricing and availability**: Free, o maglagay ng presyo.
2. **Properties**:
   - Category: **Productivity** o **Utilities & tools**
   - Privacy policy URL: `https://USERNAME.github.io/draftline/privacy.html`
3. **Age ratings**: sagutan ang questionnaire. Walang chat, walang pagkolekta ng data, at walang bayad sa loob ng app.
4. **Packages**: i-upload ang `.msix` mula sa Hakbang 3, at alisin ang lumang package. Kapag tinanong kung bakit kailangan ang `runFullTrust`: *"Draftline 2D is a classic Win32 desktop application."*
5. **Store listings**:
   - Description: maikling paliwanag kung ano ang app
   - Screenshots: `screenshots/drawing.png`, at magdagdag pa ng iba kung gusto mo
   - Keywords: halimbawa *CAD*, *2D drafting*, *DXF*, *technical drawing*
6. **Submit to the Store**. Rerepasuhin ito ng Microsoft, at makakatanggap ka ng email kapag tapos na.

## Hakbang 5: Automatic na pag-upload ng mga susunod na version

Pagkatapos maaprubahan at ma-publish ang unang submission, kusang maa-upload ng GitHub ang mga susunod na version. Ginagamit nito ang `.github/workflows/store-publish.yml` at ang Microsoft Store CLI (`msstore`). Isang beses lang itong ise-set up.

**A. Gumawa ng "susi" para sa GitHub (sa Partner Center)**
1. Sa Partner Center, i-click ang ⚙ → **Account settings → Tenants**. Kung wala pa, i-click ang **Associate Microsoft Entra ID** at gumawa o mag-ugnay ng tenant.
2. Pumunta sa **User management → Microsoft Entra applications → Add Microsoft Entra application** → **Create**. Pangalanan itong `draftline-github` at ibigay ang role na **Manager**.
3. Sa page ng application na iyon, kopyahin ang **Tenant ID** at **Client ID**. I-click ang **Add new key** at kopyahin agad ang **Key**, dahil isang beses lang itong ipapakita.
4. Kopyahin ang **Seller ID** mula sa **Account settings → Legal info** o **Developer settings**.
5. Kopyahin ang **Store ID** ng app (halimbawa `9NXXXXXXXXXX`) mula sa **Product management → Product identity**.

**B. Ilagay ang mga ito sa GitHub**

Sa repository, pumunta sa **Settings → Secrets and variables → Actions**.

| Uri | Pangalan | Ilalagay |
|---|---|---|
| Secret | `AZURE_AD_TENANT_ID` | Tenant ID |
| Secret | `AZURE_AD_APPLICATION_CLIENT_ID` | Client ID |
| Secret | `AZURE_AD_APPLICATION_SECRET` | Key |
| Secret | `SELLER_ID` | Seller ID |
| Variable | `STORE_PRODUCT_ID` | Store ID ng app |

Huwag ilagay ang mga ito sa kahit anong file sa repository. Sa Secrets lang.

**C. Paano mag-upload ng bagong version**

Pumili ng isa sa dalawa:
- **Sa website:** pumunta sa **Actions → Publish to Microsoft Store → Run workflow**, ilagay ang version (halimbawa `1.0.1`), tapos **Run**.
- **Gamit ang git:** gumawa at mag-push ng tag:

  ```powershell
  git tag store-v1.0.1
  ```

  ```powershell
  git push origin store-v1.0.1
  ```

Gagawa ang GitHub ng package mula sa repository, ia-upload ito sa Partner Center, at isusumite para marepaso. Kapag inalis mo ang tsek sa *Submit for certification right away*, mananatili itong draft para masilip mo muna sa Partner Center.

Kailangang mas mataas ang bawat version kaysa sa nauna.

## Kailan kailangang mag-upload ulit sa Store

- **Website:** i-push lang sa `main`. Kusang lalabas ang bago.
- **App sa Store:** kailangan ng bagong version sa Store sa bawat pagbabago, dahil nasa loob na ng app ang lahat at hindi na ito kumukuha sa website.

## Lisensya (dahil sa DWG reader)

Ang DWG reader ay LibreDWG, na nasa ilalim ng **GNU GPL version 3**. Dahil kasama ito sa app:
- Dapat **GPL-3.0** din ang buong Draftline. Maglagay ng `LICENSE` file na GPL-3.0 sa repository (sa GitHub: **Add file → Create new file**, pangalanang `LICENSE`, tapos piliin ang template na *GNU General Public License v3.0*).
- Dapat **public** ang source code. Ang public GitHub repository mula sa Hakbang 1 ay sapat na.
- Pwede mo pa ring ibenta ang app sa Store, pero may karapatan ang ibang tao na kopyahin at ipamigay ang code.
- Ilagay sa Store description ang linyang ito: *"Opens DWG files with LibreDWG (GPL-3.0). Source code: https://github.com/USERNAME/draftline"*.

## Paalala tungkol sa pangalan at trademark

- Huwag gamitin ang "AutoCAD" sa pangalan ng app, sa icon o sa keywords. Trademark iyon ng Autodesk at maaaring tanggihan ang app dahil dito.
- Sa description, pwede mong sabihing *"familiar command aliases"* o *"opens and saves DXF files"*. Huwag sabihing ito ay AutoCAD o gawa ng Autodesk.

## Pagsubok sa sariling computer

```powershell
powershell -ExecutionPolicy Bypass -File .\serve.ps1
```

Pagkatapos, buksan ang `http://localhost:8765/` sa Edge.
