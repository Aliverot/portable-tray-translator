# Portable Tray Translator (`TraductorRapido`)

Aplicación de escritorio ultra ligera y portable para Windows en C# (`.NET 8`, `WinForms`), diseñada para ejecutarse en segundo plano desde la bandeja del sistema (*System Tray*) y traducir texto seleccionado al instante mediante `Ctrl + Shift + T` entre **95+ idiomas** (filtrados dinámicamente según la API elegida), con soporte multi-motor en la nube y respaldo automático (*fallback*).

---

## 1. Contexto y objetivo

El objetivo del proyecto es contar con un traductor rápido multi-idioma (con detección automática e intercambio inteligente) con estas características:
- **Cero dependencias externas (0 paquetes NuGet)**: usa únicamente APIs estándar de .NET (`System.Net.Http`, `System.Text.Json`, `WinForms`) y P/Invoke nativo de Windows (`user32.dll`, `dwmapi.dll`, `uxtheme.dll`, `kernel32.dll`).
- **Portable y de un solo archivo (`PublishSingleFile`)**: genera un único ejecutable `TraductorRapido.exe` (~275 KB dependiente del runtime `.NET 8 Desktop`, o compilable como *self-contained*).
- **Configuración portable**: guarda preferencias y claves API opcionales en `config.json` junto al ejecutable.
- **Resiliencia en la nube**: 5 proveedores implementados bajo `ITranslationProvider` con prioridad automática y salto transparente cuando un motor falla o agota cuota.

---

## 2. Stack y decisiones técnicas

| Aspecto | Implementación |
| :--- | :--- |
| **Lenguaje / Runtime** | C# (`Nullable=enable`, `ImplicitUsings=enable`), `net8.0-windows` (compilado con SDK .NET `9.0.305` usando packs `8.0.20`). |
| **Interfaz gráfica** | Windows Forms (`UseWindowsForms=true`, `ApplicationHighDpiMode=PerMonitorV2`), ventana sin bordes oscura con sombra (`CS_DROPSHADOW`), bordes redondeados en Windows 11 (`DwmSetWindowAttribute`), barras de desplazamiento oscuras bajo demanda (`SetWindowTheme(..., "DarkMode_Explorer", null)` desde `uxtheme.dll`) y `ComboBox` con pintado personalizado en `WM_PAINT`. |
| **Instancia única** | `Mutex` (`Local\TraductorRapido_SingleInstance_Mutex`) en `Program.cs`. |
| **Atajo global** | Ventana oculta `NativeWindow` (`GlobalHotkeyWindow`) que registra `Ctrl + Shift + T` con `RegisterHotKey` (`MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT`). |
| **Captura de selección** | `SelectionCaptureService` espera la liberación de teclas modificadoras (`GetAsyncKeyState`), respalda el portapapeles actual, inyecta `Ctrl + C` con `SendInput` (estructura `INPUT` completa de 40 bytes segura para `x64`), detecta el cambio con `GetClipboardSequenceNumber()`, lee Unicode y restaura el portapapeles previo. |
| **Rutas portables** | `ConfigService` resuelve la carpeta del `.exe` con `Environment.ProcessPath` (evitando `Assembly.Location`, que queda vacío en `PublishSingleFile`) y escribe `config.json` de forma atómica. |
| **Publicación** | `PublishSingleFile=true`, `IncludeNativeLibrariesForSelfExtract=true`, `SelfContained=false` por defecto, `DebugType=none` en `Release`. |

---

## 3. Arquitectura y mapa de archivos

```text
Traductor/
├── TraductorRapido.csproj               # Proyecto WinForms .NET 8 sin PackageReference, PublishSingleFile
├── Program.cs                           # Punto de entrada [STAThread] con Mutex de instancia única
├── Models/
│   ├── AppConfig.cs                     # Modelo serializable a config.json (SelectedProvider, idiomas, claves, región, correo)
│   ├── LanguageCatalog.cs               # Catálogo de ~100+ idiomas y mapeo de códigos por proveedor
│   ├── ProviderMode.cs                  # Enum ProviderMode y mapeo a etiquetas del ComboBox / IDs
│   └── TranslationModels.cs             # TranslationRequest, TranslationResult, ProviderFailureKind y excepciones
├── Services/
│   ├── ConfigService.cs                 # Lectura y guardado atómico portable de config.json
│   ├── LanguageDetector.cs              # Detector heurístico multi-idioma (escritura Unicode + pistas latinas)
│   └── TranslationService.cs            # Orquestador multi-motor con filtro por idiomas soportados, fallback y autocorrección
├── Providers/
│   ├── ITranslationProvider.cs          # Contrato común de motores de traducción
│   ├── ProviderHttpHelper.cs            # Envío HTTP, clasificación de errores (429/456/403/401/5xx) y normalización
│   ├── GoogleTranslateProvider.cs       # 1. Google Translate (sin clave)
│   ├── MyMemoryTranslateProvider.cs     # 2. MyMemory (sin clave, &de={email} opcional)
│   ├── LingvaTranslateProvider.cs       # 3. Lingva Translate (sin clave)
│   ├── DeepLTranslateProvider.cs        # 4. DeepL API Free (clave opcional)
│   └── AzureTranslateProvider.cs        # 5. Azure AI Translator (clave y región opcionales)
├── Interop/
│   ├── NativeMethods.cs                 # Declaraciones P/Invoke (user32.dll, dwmapi.dll, uxtheme.dll, kernel32.dll)
│   ├── GlobalHotkeyWindow.cs            # Registro y recepción de WM_HOTKEY para Ctrl+Shift+T
│   └── SelectionCaptureService.cs       # Captura segura de texto seleccionado y restauración del portapapeles
└── UI/
    ├── DarkControls.cs                  # DarkScrollTextBox (scroll condicional + DarkMode_Explorer) y DarkComboBox (WM_PAINT)
    ├── TrayIconFactory.cs               # Generación en memoria del ícono de bandeja (GDI+)
    ├── TrayApplicationContext.cs        # Ícono en System Tray (menú Abrir / Salir) y coordinador del atajo
    └── FloatingTranslatorForm.cs        # Ventana flotante minimalista, selector de motor y paneles inline de API keys
```

---

## 4. Motores de traducción y respaldo automático (`Fallback`)

### Orden de prioridad (`ITranslationProvider`)

1. **Google** (`GoogleTranslateProvider`) — Sin clave:
   - `GET https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl={target}&dt=t&q={text}`
   - Concatena todos los segmentos devueltos en el JSON y, si la dirección se detectó automáticamente y Google detecta el idioma opuesto al supuesto, invierte y reconsulta una vez.
2. **MyMemory** (`MyMemoryTranslateProvider`) — Sin clave:
   - `GET https://api.mymemory.translated.net/get?q={text}&langpair={source}|{target}`
   - Si existe `myMemoryEmail` en `config.json`, añade `&de={email}` para ampliar el límite diario.
   - Decodifica entidades HTML y detecta límites de cuota aunque la API responda con HTTP `200` (`quotaFinished`, `responseStatus` numérico o string `429`/`403`, o mensajes `MYMEMORY WARNING:` / `QUERY LENGTH LIMIT EXCEEDED`).
3. **Lingva** (`LingvaTranslateProvider`) — Sin clave:
   - `GET https://lingva.ml/api/v1/{source}/{target}/{text}`
4. **DeepL** (`DeepLTranslateProvider`) — Con clave opcional:
   - `POST https://api-free.deepl.com/v2/translate` con cabecera `Authorization: DeepL-Auth-Key {apiKey}`.
   - Mapea `"en"` de destino a `"EN-US"` (requerido por DeepL v2) y `"es"` a `"ES"`.
5. **Azure** (`AzureTranslateProvider`) — Con clave opcional:
   - `POST https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&to={target}` con cabecera `Ocp-Apim-Subscription-Key: {apiKey}` (y `Ocp-Apim-Subscription-Region` si se configura).

### Modos del selector (`ComboBox`) y reglas de respaldo

Opciones disponibles en la ventana flotante:
- `"Auto (Sin clave primero)"`
- `"Google"`
- `"MyMemory"`
- `"Lingva"`
- `"DeepL (API)"`
- `"Azure (API)"`

Comportamiento:
- **Modo Auto**: prueba en orden `Google -> MyMemory -> Lingva`, y solo añade `DeepL` y/o `Azure` al final si ya tienen su API key guardada en `config.json`.
- **Modo manual sin clave (`Google`, `MyMemory`, `Lingva`)**: intenta primero el motor elegido; si falla por red, timeout o límite (`HTTP 429`, `456`, `403`, cuota excedida o `5xx`), salta automáticamente a los siguientes disponibles.
- **Modo manual con clave (`DeepL (API)` o `Azure (API)`)**:
  - Si no hay API key en `config.json`, abre de inmediato el **panel inline** dentro de la misma ventana para pegarla y guardarla; al pulsar **Guardar**, ejecuta la traducción automáticamente.
  - Si ya hay clave configurada y el servicio devuelve error de cuota/red/autenticación (ej. `HTTP 456` o `429`), salta automáticamente al siguiente motor disponible.
- **Indicador de motor**: la etiqueta inferior muestra `"Vía <Motor>"` (o `"Vía <Motor> (respaldo)"` con detalle del fallo en el tooltip).

---

## 5. Configuración portable (`config.json`)

Al iniciar la aplicación por primera vez se crea `config.json` en la misma carpeta del `.exe`:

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

- **Selector de idiomas**: incluye listas de origen (`Auto (Detectar)` + idiomas) y destino filtradas dinámicamente según los idiomas que soporta cada API seleccionada (~100+ idiomas en Google/MyMemory/Lingva/Azure y ~35 idiomas en DeepL).
- Se puede gestionar sin editar `config.json` manualmente:
  - **Prompt inline automático**: aparece al elegir `DeepL (API)` o `Azure (API)` sin clave guardada.
  - **Botón de llave** (junto al `ComboBox`): abre el panel inline para editar o borrar claves de DeepL, Azure, región de Azure y correo opcional de MyMemory.
- Mientras alguno de los paneles de claves esté abierto, la ventana **no** se cierra al perder el foco para permitir cambiar de ventana (`Alt + Tab`) y copiar la clave.

---

## 6. Cómo ejecutarlo y probarlo

### Opción A: Descargar el ejecutable portable (Releases)

1. Descarga `TraductorRapido.exe` desde la sección **Releases** de GitHub (o tras compilar en `bin\Release\net8.0-windows\win-x64\publish\TraductorRapido.exe`).
2. Ejecútalo directamente (requiere [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) en la versión ligera de ~275 KB).

*(Nota: la aplicación inicia minimizada en la bandeja del sistema — ícono azul con `"T"` junto al reloj, posiblemente dentro de `^` Mostrar iconos ocultos).*

### Opción B: Clonar y ejecutar desde el código fuente

```powershell
git clone https://github.com/Aliverot/portable-tray-translator.git
cd portable-tray-translator
dotnet run
```

### Opción C: Recompilar o generar un `.exe` 100% autocontenido (*self-contained*)

- **Publicación portable ligera** (requiere .NET 8 Desktop Runtime en el equipo destino; ~275 KB):
  ```powershell
  dotnet publish -c Release -r win-x64
  ```
- **Publicación autocontenida** (no requiere tener .NET 8 instalado en el equipo destino; mayor tamaño):
  ```powershell
  dotnet publish -c Release -r win-x64 -p:SelfContained=true
  ```

### Lista de verificación manual para probar la app

1. **Bandeja del sistema**: confirma que aparece el ícono `"T"` en la bandeja; clic derecho muestra **Abrir** y **Salir** (doble clic también abre la ventana).
2. **Atajo global (`Ctrl + Shift + T`)**: selecciona texto en cualquier idioma en el Bloc de notas, navegador o editor y pulsa `Ctrl + Shift + T`. Debe aparecer la ventana flotante junto al cursor con la traducción y la etiqueta de par + motor (ej. `EN → ES · Vía Google`).
3. **Barra de idiomas (`Origen ⇄ Destino`) y edición manual**: elige cualquier par de idiomas en los selectores, pulsa `⇄` para invertir la dirección o escribe texto en la caja superior y pulsa `Enter` para traducir.
4. **Copiar y cierre rápido**: pulsa **Copiar** (cambia brevemente a `✓ Copiado`), luego prueba cerrar la ventana con `Esc` o haciendo clic fuera de ella.
5. **Claves API inline**: cambia el selector a `DeepL (API)` o `Azure (API)` sin clave guardada; debe desplegarse el cuadro inline para pegar la clave y traducir al pulsar **Guardar**. Pulsa el ícono de **llave** para editar o borrar claves y verifica los cambios en `config.json`.
6. **Cierre completo**: clic derecho en el ícono de la bandeja -> **Salir**.

---

## 7. Estado actual del proyecto

**Estado**: Implementado, compilado, publicado y verificado con pruebas automatizadas con mocks y prueba de arranque portable.

### Resultados verificados

- **Compilación (`Debug` y `Release`)**: `dotnet build -c Debug` y `dotnet build -c Release` completados con **0 advertencias y 0 errores**.
- **Publicación `PublishSingleFile`**: `dotnet publish -c Release -r win-x64` generó `TraductorRapido.exe` (`274,621` bytes) en `bin\Release\net8.0-windows\win-x64\publish\`, sin DLLs ni archivos `.pdb` adicionales.
- **Pruebas unitarias y mocks HTTP**: **56 passed, 0 failed**, cubriendo:
  - Detección multi-idioma (`LanguageDetector` con scripts Unicode y heurística latina).
  - Catálogo de idiomas (`LanguageCatalog`), filtrado por proveedor y mapeo de códigos para los 5 motores.
  - Carga, guardado y limpieza portable de `config.json` en `ConfigService` (incluyendo `sourceLanguage` y `targetLanguage`).
  - Construcción de URLs, cabeceras (`Authorization: DeepL-Auth-Key ...`, `Ocp-Apim-Subscription-Key`, `Ocp-Apim-Subscription-Region`, `&de=`), cuerpos JSON y parseo de respuestas en los 5 proveedores.
  - Prioridad de `Auto`, omisión de proveedores no compatibles o sin clave, fallback ante HTTP `429`, `456`, `403` y cuota de MyMemory, excepción `MissingApiKey` en modo manual sin clave y corrección automática de dirección.
- **Pruebas de UI**: **8 passed, 0 failed**, validando `DarkScrollTextBox` (scroll condicional), `DarkComboBox` (límite de 12 elementos y `WM_PAINT`) y filtrado dinámico de idiomas al cambiar a `DeepL (API)` en `FloatingTranslatorForm`.
- **Prueba de arranque portable (*smoke test*)**: copia aislada de `TraductorRapido.exe` ejecutada durante 2 segundos; permaneció activa en segundo plano (`HasExited=False`) y creó automáticamente `config.json` junto al ejecutable.

### Pendiente / Opcional a futuro

- **Validación interactiva en vivo**: probar manualmente `Ctrl + Shift + T` y los endpoints reales en red desde tu sesión de Windows (las pruebas automatizadas usaron respuestas HTTP simuladas).
- **Mejoras opcionales posibles**: opción de iniciar con Windows en el menú contextual, atajo configurable en `config.json` o historial breve de traducciones.
