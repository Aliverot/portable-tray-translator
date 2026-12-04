# Portable Tray Translator (`TraductorRapido` v1.1.0)

Aplicación de escritorio ultra ligera y portable para Windows en C# (`.NET 8`, `WinForms`), diseñada para ejecutarse en segundo plano desde la bandeja del sistema (*System Tray*) y traducir texto seleccionado al instante mediante `Ctrl + Shift + T` entre **95+ idiomas** (filtrados dinámicamente según la API elegida), con captura híbrida **Windows UI Automation + portapapeles seguro**, caché LRU en memoria y respaldo automático (*fallback*) entre 5 motores en la nube.

---

## 1. Contexto y objetivo

El objetivo del proyecto es contar con un traductor rápido multi-idioma (con detección automática e intercambio inteligente) con estas características:
- **Cero dependencias externas en la app principal (0 `<PackageReference>`)**: usa únicamente BCL de `.NET 8`, `WinForms` y APIs nativas Win32/COM (`UIAutomationCore.dll`, `user32.dll`, `advapi32.dll`, `dwmapi.dll`, `uxtheme.dll`, `kernel32.dll`).
- **Portable y de un solo archivo (`PublishSingleFile`)**: compilable como ejecutable portable ligero (`win-x64-lite`, dependiente de `.NET 8 Desktop Runtime`) o autocontenido (`win-x64-standalone`, sin requisitos previos).
- **Captura segura de selección**: prioriza *Windows UI Automation* (`IUIAutomation` `TextPattern` en hilo MTA con timeout corto) sin tocar el portapapeles ni enviar teclas; recurre a `SendInput(Ctrl+C)` solo como respaldo excluyendo terminales/consolas (para nunca enviar `SIGINT` `^C`), detectando ventanas elevadas (UIPI), preservando múltiples formatos del portapapeles y excluyendo la restauración del historial `Win + V`.
- **Configuración portable y resiliente**: guarda preferencias y claves API opcionales en `config.json` junto al ejecutable (con ocultamiento visual `UseSystemPasswordChar` y botón mostrar/ocultar en la UI), caché por timestamp y respaldo automático `.corrupt.bak` sin sobrescritura destructiva ante JSON dañado o bloqueos transitorios.
- **Resiliencia en la nube**: 5 proveedores implementados bajo `ITranslationProvider` con prioridad automática, caché LRU de 64 entradas, presupuesto máximo de tiempo global y salto transparente cuando un motor falla o agota cuota.

---

## 2. Stack y decisiones técnicas

| Aspecto | Implementación |
| :--- | :--- |
| **Lenguaje / Runtime** | C# (`Nullable=enable`, `ImplicitUsings=enable`), `net8.0-windows`, versión `1.1.0`. |
| **Interfaz gráfica** | Windows Forms (`UseWindowsForms=true`, `ApplicationHighDpiMode=PerMonitorV2`, `AutoScaleMode=None` con escalado manual por `DeviceDpi / 96f` y fuentes compartidas en `GraphicsUnit.Pixel`), ventana oscura con sombra (`CS_DROPSHADOW`), bordes redondeados en Windows 11 (`DwmSetWindowAttribute`), `DarkScrollTextBox` con `ShowScrollBar` sin recrear handle (preserva `Ctrl + Z`) y `DarkComboBox` con doble búfer en `OnPaint`. |
| **Instancia única** | `Mutex` (`Local\TraductorRapido_SingleInstance_Mutex`) + `EventWaitHandle` (`Local\TraductorRapido_ActivateEvent`) para activar la ventana principal si se lanza una segunda instancia. |
| **Atajo global** | Ventana oculta `NativeWindow` (`GlobalHotkeyWindow`) que registra `Ctrl + Shift + T` con `RegisterHotKey` (`MOD_CONTROL \| MOD_SHIFT \| MOD_NOREPEAT`) y comparación segura `WParam == (nint)HotkeyId`. |
| **Captura híbrida** | `UiAutomationCapture` (COM nativo `CUIAutomation8`/`CUIAutomation` en hilo MTA con timeout de 180 ms) + respaldo en `SelectionCaptureService` con protección de consolas (`ConsoleWindowClass`, `CASCADIA_HOSTING_WINDOW_CLASS`, `mintty`, `PuTTY`, `WezTerm`, `Alacritty`), detección de elevación UIPI, respaldo multi-formato del portapapeles y exclusión de `Win + V`. |
| **Red y caché** | `SocketsHttpHandler` (`PooledConnectionLifetime=2m`, `ConnectTimeout=4s`, descompresión automática), límite de búfer de 2 MB, timeout por proveedor de 10 s, presupuesto global de 22 s y caché LRU (`TranslationCache`, 64 entradas). |
| **Rutas portables** | `ConfigService` resuelve la carpeta del `.exe` con `Environment.ProcessPath`, cachea por timestamp devolviendo `.Clone()`, tolera bloqueos `IOException` sin sobrescribir y respalda archivos corruptos en `config.json.corrupt.bak`. |
| **Publicación y pruebas** | Solución `TraductorRapido.sln` con `tests/TraductorRapido.Tests` (xUnit) y perfiles `win-x64-lite` / `win-x64-standalone` (`PublishSingleFile` condicionado a `RuntimeIdentifier != ''`). |

---

## 3. Arquitectura y mapa de archivos

```text
Traductor/
├── TraductorRapido.sln                  # Solución principal (app + suite de pruebas)
├── TraductorRapido.csproj               # Proyecto WinForms .NET 8 (0 PackageReference, ApplicationIcon)
├── Program.cs                           # Punto de entrada [STAThread], Mutex, EventWaitHandle y manejadores globales
├── Assets/
│   └── app.ico                          # Ícono multi-tamaño (16x16, 32x32, 48x48) del ejecutable
├── Properties/
│   └── PublishProfiles/
│       ├── win-x64-lite.pubxml          # Perfil portable ligero (SelfContained=false, SingleFile)
│       └── win-x64-standalone.pubxml    # Perfil autocontenido (SelfContained=true, SingleFile comprimido)
├── Models/
│   ├── AppConfig.cs                     # Modelo serializable a config.json con normalización canónica
│   ├── LanguageCatalog.cs               # Catálogo de ~100+ idiomas y mapeo de códigos por proveedor
│   ├── ProviderMode.cs                  # Enum ProviderMode, mapeo de etiquetas/IDs e IndexOf
│   └── TranslationModels.cs             # TranslationRequest, TranslationResult, ProviderFailureKind y excepciones
├── Services/
│   ├── ConfigService.cs                 # Carga con caché por timestamp, respaldo .corrupt.bak y guardado atómico
│   ├── LanguageDetector.cs              # Detector heurístico en pase único (scripts Unicode proporcionales + pistas latinas)
│   ├── TranslationCache.cs              # Caché LRU thread-safe en memoria (64 entradas)
│   └── TranslationService.cs            # Orquestador multi-motor con cortocircuito local, caché, fallback y presupuesto global
├── Providers/
│   ├── ITranslationProvider.cs          # Contrato común de motores de traducción
│   ├── ProviderHttpHelper.cs            # Envío HTTP, clasificación de errores (429/456/403/401/5xx) y normalización
│   ├── GoogleTranslateProvider.cs       # 1. Google Translate (sin clave, GET <= 1200 chars / POST > 1200 chars)
│   ├── MyMemoryTranslateProvider.cs     # 2. MyMemory (sin clave, &de={email} opcional, validación previa de 500 bytes UTF-8)
│   ├── LingvaTranslateProvider.cs       # 3. Lingva Translate (sin clave, soporte de '/' vía '／' y detectedSource)
│   ├── DeepLTranslateProvider.cs        # 4. DeepL API Free (:fx) y Pro (clave opcional)
│   └── AzureTranslateProvider.cs        # 5. Azure AI Translator (clave y región opcionales, HTTP 403 como auth)
├── Interop/
│   ├── NativeMethods.cs                 # Declaraciones P/Invoke (user32, advapi32, dwmapi, uxtheme, kernel32)
│   ├── GlobalHotkeyWindow.cs            # Registro y recepción segura x64 de WM_HOTKEY para Ctrl+Shift+T
│   ├── UiAutomationCapture.cs           # Captura nativa COM (IUIAutomation TextPattern) en hilo MTA con timeout
│   └── SelectionCaptureService.cs       # Orquestador UIA + Ctrl+C con protección de consolas, UIPI y portapapeles sin Win+V
├── UI/
│   ├── DarkControls.cs                  # DarkScrollTextBox (ShowScrollBar + Ctrl+Z) y DarkComboBox (OnPaint + High-DPI)
│   ├── TrayIconFactory.cs               # Generación adaptativa a SmallIconSize / IconSize en memoria
│   ├── TrayApplicationContext.cs        # Bandeja del sistema, SocketsHttpHandler, control de reentrada y ciclo de vida
│   └── FloatingTranslatorForm.cs        # Ventana flotante PerMonitorV2, claves ocultables y fuentes compartidas
└── tests/
    └── TraductorRapido.Tests/           # Suite xUnit (Config, Detector, Catálogo, Proveedores, Servicio y UI STA)
```

---

## 4. Motores de traducción y respaldo automático (`Fallback`)

1. **Google** (`GoogleTranslateProvider`) — Sin clave:
   - `GET` hasta 1200 caracteres y `POST` (`FormUrlEncodedContent`) para textos largos.
2. **MyMemory** (`MyMemoryTranslateProvider`) — Sin clave:
   - Valida el límite de 500 bytes UTF-8 localmente antes de llamar a red y añade `&de={email}` si está configurado.
3. **Lingva** (`LingvaTranslateProvider`) — Sin clave:
   - Reemplaza `'/'` por `'／'` (`\uFF0F`) en la ruta para evitar `404` en URLs/fechas, restaura `'/'` en la salida y lee `info.detectedSource`.
4. **DeepL** (`DeepLTranslateProvider`) — Con clave opcional:
   - Selecciona automáticamente `https://api-free.deepl.com/v2/translate` para claves terminadas en `:fx` y `https://api.deepl.com/v2/translate` para claves Pro.
5. **Azure** (`AzureTranslateProvider`) — Con clave opcional:
   - Clasifica HTTP `403` como error de autenticación/permisos/cuota y mapea códigos específicos (`ny` → `nya`, `hmn` → `mww`).

---

## 5. Compilación, pruebas y publicación

### Compilar toda la solución (`Debug` y `Release`)

```powershell
dotnet build TraductorRapido.sln -c Debug
dotnet build TraductorRapido.sln -c Release
```

### Ejecutar la suite de pruebas automatizadas (`xUnit`)

```powershell
dotnet test TraductorRapido.sln -c Release
```

### Ejecutar la aplicación desde código fuente

```powershell
dotnet run --project TraductorRapido.csproj
```

### Publicar ejecutable de un solo archivo (`PublishSingleFile`)

- **Portable ligero** (requiere [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)):
  ```powershell
  dotnet publish TraductorRapido.csproj -c Release -r win-x64 -p:PublishProfile=win-x64-lite
  ```
- **Autocontenido (*self-contained*)** (sin requisitos previos en el equipo destino):
  ```powershell
  dotnet publish TraductorRapido.csproj -c Release -r win-x64 -p:PublishProfile=win-x64-standalone -p:SelfContained=true
  ```

---

## 6. Configuración portable (`config.json`)

Al iniciar la aplicación por primera vez se crea `config.json` junto al ejecutable:

```json
{
  "selectedProvider": "Auto",
  "sourceLanguage": "auto",
  "targetLanguage": "es",
  "deepLApiKey": "",
  "azureApiKey": "",
  "azureRegion": "",
  "myMemoryEmail": ""
}
```

- Las claves se muestran ocultas por defecto (`UseSystemPasswordChar`) en los paneles inline, con botones **Ver / Ocultar** y **Mostrar claves / Ocultar claves** que se restablecen al cerrar cada panel.
- Si `config.json` resulta dañado externamente, nunca se sobrescribe automáticamente: se respalda en `config.json.corrupt.bak` y la aplicación opera con valores en memoria hasta guardar explícitamente nuevos cambios.
