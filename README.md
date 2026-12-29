# Monexus Launcher para Windows

El sitio de descarga, el launcher WPF y los scripts están en esta carpeta. El instalador contiene el launcher y su runtime .NET para Windows x64. El botón **Install Game** descarga el jugador de Unity. En el menú de perfil, elige **Sign in** para iniciar sesión antes de jugar. El juego también conserva su pantalla de acceso.

## Biblioteca de juegos

El launcher abre la ficha de **Sidney Harbour**. Pulsa **Sidney** en la barra lateral para volver al inicio de la ficha. El logotipo del juego permite cambiar la portada. **Play** muestra **Starting game** y bloquea los clics repetidos mientras se abre el juego.

En **Books** puedes explorar los libros de Thea Dueck en orden de lectura, el paquete de los tres primeros y las ediciones en español. Los enlaces de compras, patrones y autora se abren en el navegador. El botón de perfil comparte la sesión de Sidney Harbour. El registro de cuentas se hace dentro del juego.

**Settings** guarda el idioma del launcher, el comportamiento al jugar, las actualizaciones y la carpeta de Sidney Harbour en `launcher-settings.json` junto a `launcher.lock`. **Open when Windows starts** controla un acceso directo en la carpeta Inicio del usuario de Windows. Por defecto está desactivado. **Hide Launcher** oculta la ventana cuando aparece el juego y la recupera al salir. **Keep Open** la mantiene visible.

**Update Automatically** viene activado. Al abrir el launcher, se comprueba si existe una nueva versión del launcher y se actualiza el juego instalado si está cerrado. La actualización del launcher sigue pidiendo confirmación antes de reiniciar. Puedes desactivar esta opción y usar **Check for Updates** en Settings. **Play** siempre comprueba la versión obligatoria.

En **Install Folder → Change** elige una carpeta local vacía para copiar la versión activa de Sidney Harbour. La instalación original se conserva y puedes volver a seleccionarla. Si eliges una carpeta de instalación anterior, se comprueba su versión antes de jugar.

Pulsa **SH** para abrir **Browse games**. **Installed only** filtra el catálogo por los juegos instalados en esta PC. Selecciona **View game** para abrir la ficha y usar **Install Game** o **Play**. Si hay una actualización obligatoria, **Play** la instala antes de abrir el juego.

En **Game Options → Check for Updates** puedes comprobar el launcher, el título seleccionado y los demás juegos instalados. **Check again** repite la consulta si falla la conexión. Si elegiste **Later** al abrir el launcher, puedes usar **Update launcher** en esta ventana. **Update game** instala la actualización sin abrir el juego.

La insignia de perfil muestra el nombre guardado por el juego en esta PC o **Sign in**. El launcher y la versión de distribución comparten la sesión de Firebase en `%LOCALAPPDATA%\Sidney Harbour\sidney_account.json`. Windows protege el token con DPAPI. Cierra la sesión en cualquiera de las dos aplicaciones si compartes la PC. **See What’s New** lleva a las notas de la versión. El artículo se incluye en `Launcher/HarbourNews.xaml` y se distribuye con el launcher. Los datos de la descarga y el espacio necesario se calculan a partir del manifiesto firmado de cada juego.

Para añadir un título, incorpora una entrada a `Launcher/games.json` con ID único, nombre, descripción, ejecutable de Windows en la raíz del paquete y los archivos adicionales que requiere para arrancar. Dale un nombre de manifiesto y un prefijo de paquete exclusivos. Si tiene portada, inclúyela como recurso de WPF en el proyecto. Un título sin portada usa el fondo de la biblioteca. Cada juego nuevo se instala bajo `%LOCALAPPDATA%\Monexus\Games\<id>`; Sidney Harbour conserva su ruta original.

Empaqueta el directorio de distribución del nuevo juego con `Tools/Pack-Game.ps1 -GameId $id -BuildDir $build -ReleaseVersion $version -ChannelDir $channel -ManifestThumbprint $key.Thumbprint`. Publica el ZIP en una release de GitHub, añade su ruta a `site/vercel.json` y copia su manifiesto firmado a `site/beta`. Distribuye el catálogo ampliado en una actualización del launcher. Las futuras actualizaciones de ese juego solo requieren un ZIP versionado con su manifiesto. El empaquetado de Sidney Harbour sigue comprobando su procedencia de Unity.

## Configuración de acceso

Al compilar, el launcher incorpora la configuración pública de Firebase que Unity genera en `../SidneyHarbor/SidneyHarbor/Assets/Sidney/Resources/Account/firebase.json`. Si usas otra carpeta, define la variable de entorno `SidneyFirebaseConfig` con la ruta absoluta de ese archivo antes de compilar. Sin la configuración, el acceso sigue disponible en el juego. El launcher nunca guarda la contraseña.

## De la rama de Unity al jugador

La rama de origen del juego es `SidneyHarbourMain` en `RafaelAlvizo/SidneyHarbour`. La aplicación de Windows, la web y las herramientas se mantienen en `main` de `RafaelAlvizo/Monexus-Launcher`. Cada componente tiene su propio número de versión.

1. El equipo integra los cambios del juego en `SidneyHarbourMain`. Cuando decide lanzar una versión, sincroniza el checkout de release y genera la build de Windows con el script de Unity.
2. `Pack-Game.ps1 -GameRepo` comprueba la rama local, el commit actual de esa rama en GitHub y los registros `built-from.txt` y `version.txt` de la build. Guarda el repositorio, la rama, el SHA completo y la versión en el campo `Source` del manifiesto firmado.
3. El responsable de la release publica el ZIP y después `game.json` en el canal HTTPS configurado en el instalador. Esta publicación activa el aviso **Update Required to Play**. Cada merge puede probarse antes de distribuirlo.
4. Para cambiar la aplicación del launcher, incrementa su versión en `Pack-Launcher.ps1` y publica el NUPKG y `launcher.json`. Velopack aplica esa actualización por separado.

Para verificar la procedencia de una build existente, ejecuta desde la raíz de este proyecto:

```powershell
.\Tools\Get-GameReleaseSource.ps1 -GameRepo '..\SidneyHarbor\SidneyHarbor'
```

Este comando consulta GitHub con el acceso Git del equipo de release. Los jugadores solo necesitan acceso al sitio y a los archivos públicos de la release. [Descarga oficial para Windows](https://sidney-harbour-launcher.vercel.app)

## Generar un instalador de prueba

Usa PowerShell 7.2 o posterior en Windows x64. Ejecuta los bloques desde **Monexus Launcher**, preferentemente en D:. La preparación inicial usa Internet para obtener el SDK .NET 10.0.405 de Microsoft y Velopack 1.2.161 de NuGet. El SDK se comprueba con SHA-512. El SDK, los paquetes NuGet, los temporales y las herramientas se guardan en `.work`. Conserva `Launcher/packages.lock.json` al versionar el proyecto.

```powershell
Set-Location 'D:\WORK\VIDEOGAMES\Monexus Launcher'
.\Tools\Prepare.ps1
.\Tools\New-TestSigner.ps1

$unity = (Resolve-Path '..\SidneyHarbor\SidneyHarbor').Path
$demo = Join-Path $PWD ('artifacts\demo-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$channel = Join-Path $demo 'channel'
$gameRoot = Join-Path $demo 'player'
.\Tools\Pack-Game.ps1 -GameRepo $unity -ChannelDir $channel
.\Tools\Pack-Launcher.ps1 -Version 1.0.0 -ChannelDir $channel -LocalGameDirectory $gameRoot
Invoke-Item "$demo\site\index.html"
```

Selecciona **Download the launcher** y abre `SidneyHarbourSetup.exe` desde las descargas del navegador. Windows registra **Sidney Harbour** como aplicación del usuario y crea la entrada de Inicio. El launcher se abre al terminar. En **Game Options** puedes añadir o quitar el acceso directo con **Add Desktop Shortcut** o **Remove Desktop Shortcut**. Selecciona **Install Game**, espera a que aparezca **Play** y pulsa ese botón para entrar. En aperturas posteriores, usa el mismo acceso de Inicio o del escritorio. Las ediciones local y pública tienen identificadores de instalación distintos y utilizan el mismo nombre de acceso directo.

El instalador está en `$demo\site\downloads\SidneyHarbourSetup.exe`. El sitio estático listo para servir está en `$demo\site`. Sus fuentes están en `site`. La compilación local guarda la ruta absoluta del canal de prueba. Mantén ese canal en su ubicación durante las pruebas. El parámetro opcional `-LocalGameDirectory` permite instalar el juego de prueba en D:.

## Probar con dos builds

1. Empaqueta la build A con el bloque anterior y ábrela con **Play**. Puedes mantener el juego abierto mientras preparas B.
2. En el checkout de release de Unity, sincroniza la rama y genera la siguiente build con el flujo del equipo. Para el ejemplo, A es `0.3.8` y B es `0.3.9`. Usa una versión superior a la de A. El script de Unity vuelve a generar su carpeta de release. Para pruebas locales con dos builds archivadas puedes usar `-BuildDir` con las copias y la clave local de prueba.
3. Empaqueta B en el mismo canal y vuelve a abrir **Sidney Harbour** desde su acceso directo.

```powershell
git -C $unity switch SidneyHarbourMain
if ($LASTEXITCODE) { throw 'No se pudo seleccionar SidneyHarbourMain.' }
git -C $unity pull --ff-only origin SidneyHarbourMain
if ($LASTEXITCODE) { throw 'No se pudo sincronizar el checkout de release.' }
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$unity\Tools\release.ps1" -ReleaseVersion 0.3.9
if ($LASTEXITCODE) { throw 'La build de Unity falló.' }
.\Tools\Pack-Game.ps1 -GameRepo $unity -ChannelDir $channel
```

Pulsa **Play**. Si A sigue abierta, el launcher espera a que la cierres antes de activar B. Después abre B desde su carpeta de instalación. Para comprobarlo, lee `$gameRoot\active.json` y el `version.txt` de la carpeta indicada bajo `versions`. Una comprobación adicional al pulsar **Play** detecta las publicaciones realizadas mientras el launcher estaba abierto.

Para probar una actualización **del launcher**, usa el mismo canal, clave y directorio de juego. Cierra el launcher, empaqueta una versión superior y abre el acceso directo. Desde la versión `1.2.1`, aparece **New version available** con el número de la versión disponible. **Update now** descarga la actualización verificada y reinicia el launcher. **Later** vuelve a la biblioteca y aplaza el aviso hasta la próxima apertura. Las actualizaciones obligatorias de cada juego se siguen comprobando antes de jugar. Las instalaciones anteriores a `1.2.1` reciben el cambio con su actualizador automático.

```powershell
.\Tools\Pack-Launcher.ps1 -Version 1.0.1 -ChannelDir $channel -LocalGameDirectory $gameRoot
```

## Publicar la beta de Windows

La primera beta ofrece el launcher `1.0.5` y la build probada `0.3.8` del juego. El botón de Vercel descarga el instalador desde una release pública en GitHub. Los manifiestos en `site/beta` se sirven desde Vercel. Las redirecciones en `site/vercel.json` apuntan a los archivos versionados de GitHub Releases. Windows puede advertir de un editor desconocido o bloquear el instalador beta. Las firmas de los manifiestos y los hashes SHA-256 siguen siendo obligatorios.

Para reproducir la primera beta, usa su tag `windows-beta-1.0.5`, un directorio vacío y PowerShell 7 en la PC de release. Conserva la clave privada del canal bajo la cuenta de Windows que ejecuta la firma. La beta usa una clave RSA no exportable del almacén de certificados de esa cuenta. Para rotarla, distribuye un launcher que confíe en la siguiente clave mientras todavía tengas acceso a la anterior.

```powershell
.\Tools\Prepare.ps1
$unity = (Resolve-Path '..\SidneyHarbor\SidneyHarbor').Path
$key = Get-ChildItem Cert:\CurrentUser\My | Where-Object Subject -eq 'CN=Monexus Sidney Harbour Release Manifests'
if (@($key).Count -ne 1 -or !$key.HasPrivateKey) { throw 'Se necesita la clave de firma del canal.' }
$channel = Join-Path $PWD 'artifacts\beta\channel'
git -C $unity fetch origin SidneyHarbourMain
.\Tools\Pack-Game.ps1 -GameRepo $unity -ChannelDir $channel -ManifestThumbprint $key.Thumbprint -ReleaseCommit ff3e60b554f6ed2ae4984e07eba5282d94b48b7f
.\Tools\Pack-Launcher.ps1 -UnsignedBeta -Version 1.0.5 -ChannelDir $channel -ManifestThumbprint $key.Thumbprint -PublicChannelUrl 'https://sidney-harbour-launcher.vercel.app/beta/'
```

Para una nueva publicación, cambia las versiones, el tag y los archivos en el siguiente ejemplo. Usa el checkout de la build probada. `-ReleaseCommit` comprueba que su SHA coincide con el checkout, los registros de Unity y un antepasado de la rama remota. Al omitirlo se exige la punta actual de la rama.

```powershell
$tag = 'windows-beta-1.0.5'
$repo = 'RafaelAlvizo/Monexus-Launcher'
$exe = '.\artifacts\beta\site\downloads\SidneyHarbourSetup.exe'
gh release create $tag $exe "$channel\SidneyHarbour-0.3.8.zip" "$channel\Monexus.SidneyHarbour-1.0.5-full.nupkg" --repo $repo --draft --prerelease --title 'Sidney Harbour for Windows · Public beta' --notes 'Unsigned Windows installer. Launcher 1.0.5, game 0.3.8.'
if ($LASTEXITCODE) { throw 'Falló la carga de archivos.' }
gh release edit $tag --repo $repo --draft=false --prerelease
if ($LASTEXITCODE) { throw 'Falló la publicación de la beta.' }
Copy-Item "$channel\game.json","$channel\launcher.json" -Destination site/beta
```

Actualiza `site/vercel.json` con las nuevas rutas del instalador y los paquetes. Conserva las rutas de paquetes anteriores. Incluye los dos manifiestos y las rutas en el mismo despliegue para cambiar de versión de forma atómica. Desde la raíz del repo, despliega el directorio `site` en el proyecto existente y prueba el enlace en Windows.

```powershell
npx vercel deploy --prod --cwd site --scope rafaelalvizorol-gmailcoms-projects
```

Para publicar solo una actualización del launcher, incrementa `-Version` en `Pack-Launcher.ps1`, carga el nuevo NUPKG y el instalador en su propio tag, y cambia el destino de `/downloads/SidneyHarbourSetup.exe`. Añade la redirección del nuevo NUPKG y actualiza únicamente `site/beta/launcher.json`. La biblioteca `1.1.0` usa el tag `windows-beta-1.1.0` y conserva el ZIP de Sidney Harbour de la primera beta. [Descargas del launcher](https://github.com/RafaelAlvizo/Monexus-Launcher/releases)

## Publicación con firma de editor de Windows

Para distribuir el launcher, `Pack-Launcher.ps1 -Public` verifica la firma Authenticode del instalador y genera `artifacts/public/site` con el botón **Download the launcher** apuntando a su propio `downloads/SidneyHarbourSetup.exe`. Publica primero el canal HTTPS y comprueba que sirve sus dos manifiestos y los paquetes correspondientes. Después despliega la carpeta pública generada en el proyecto existente de Vercel.

Se necesitan un certificado RSA de firma de manifiestos con clave privada accesible desde `Cert:\CurrentUser\My` y un certificado de firma de código válido para distribución en Windows. Para firmar también el ejecutable de Unity, ten `signtool.exe` del Windows SDK en PATH o pasa su ruta con `-SignTool`. Usa un equipo de firma controlado. La clave privada se usa mediante el proveedor criptográfico de Windows. Solo la clave pública del manifiesto se entrega en el launcher. El certificado de `New-TestSigner.ps1` sirve para pruebas locales.

Configura las dos huellas públicas de certificado en las variables de entorno del ejemplo y sustituye la URL por el directorio HTTPS definitivo. Un canal público solo acepta HTTPS. El dominio de ejemplo es `downloads.example.com`. El instalador inicial debe ofrecerse desde el sitio oficial con firma Authenticode válida.

```powershell
.\Tools\Prepare.ps1
$feedKey = $env:SIDNEY_MANIFEST_THUMBPRINT
$codeKey = $env:SIDNEY_CODESIGN_THUMBPRINT
if (!$feedKey -or !$codeKey) { throw 'Configura las dos huellas de certificado.' }
$publicDir = Join-Path $PWD 'artifacts\public\channel'
.\Tools\Pack-Game.ps1 -ChannelDir $publicDir -ManifestThumbprint $feedKey -CodeSignThumbprint $codeKey
.\Tools\Pack-Launcher.ps1 -Public -Version 1.0.0 -ChannelDir $publicDir -PublicChannelUrl 'https://downloads.example.com/sidney-harbour/windows/' -ManifestThumbprint $feedKey -CodeSignThumbprint $codeKey
Get-AuthenticodeSignature .\artifacts\public\site\downloads\SidneyHarbourSetup.exe
```

Una vez disponible el canal, publica la versión del sitio que contiene el instalador. Para las siguientes publicaciones usa esta misma carpeta generada.

```powershell
npx vercel link --yes --cwd artifacts/public/site --project sidney-harbour-launcher --scope rafaelalvizorol-gmailcoms-projects
npx vercel deploy --prod --cwd artifacts/public/site --scope rafaelalvizorol-gmailcoms-projects
```

Los scripts preparan los archivos locales. Configura su alojamiento con estas rutas.

- Sirve el contenido de `artifacts/public/site/` desde el sitio oficial. Conserva la ruta relativa `downloads/SidneyHarbourSetup.exe`.
- Sirve los archivos de `artifacts/public/channel/` bajo `PublicChannelUrl`. Se admiten redirecciones HTTPS hacia un CDN. Usa tipos binarios para ZIP, NUPKG y EXE, y JSON para manifiestos.
- En cada publicación, transfiere primero los paquetes versionados completos. Sustituye después el manifiesto correspondiente mediante una operación atómica del alojamiento. Usa revalidación o `Cache-Control: no-store` para `game.json`, `launcher.json` y el instalador de nombre fijo. Los paquetes versionados pueden tener caché inmutable. Conserva los paquetes anteriores para descargas en curso.
- Publica las correcciones con un número de versión superior. El contenido de una versión es inmutable. Usa la misma clave de manifiestos para actualizaciones sucesivas. Para rotarla, distribuye primero un launcher que confíe en la nueva clave a través del canal que todavía reconoce la anterior.

## Instalación y confianza

| Componente | Formato y verificación | Ubicación pública por usuario |
| --- | --- | --- |
| Launcher | Velopack instala, crea los accesos directos y reemplaza su propia versión. Un `IUpdateSource` verifica el feed firmado antes de entregar sus activos al `UpdateManager`. Se exige SHA-256 en cada activo, también al reutilizar un paquete descargado. | `%LOCALAPPDATA%\Monexus.SidneyHarbour` |
| Juego | ZIP completo de la salida pública Unity, manifiesto RSA PKCS#1 v1.5 con SHA-256, tamaño descargado, tamaño descomprimido y hash SHA-256 del ZIP. | `%LOCALAPPDATA%\Monexus\Sidney Harbour Game` |
| Cuenta y partidas | El juego de release conserva su propio directorio de perfil. | `%LOCALAPPDATA%\Sidney Harbour` |

Ambos manifiestos contienen el contenido firmado y su firma en un único JSON. La firma cubre el nombre de manifiesto, un salto de línea y sus bytes exactos. Los paquetes locales pasan las mismas comprobaciones. Los archivos se preparan en `staging`, en el mismo volumen que `versions`. Tras verificar el paquete, extraer el jugador completo y esperar al cierre del juego, se reemplaza atómicamente `active.json`. El launcher conserva la versión activa cuando falla una descarga o instalación. Al reintentar vuelve a descargar el paquete. Un bloqueo de archivo de Windows serializa los lanzamientos sobre una misma instalación. El último error técnico queda en `last-error.txt` en la carpeta del juego.

Velopack ofrece el instalador por usuario, los accesos directos y la actualización del proceso instalado. Su API requiere una aplicación instalada con Velopack para aplicar sus actualizaciones. El juego se entrega como un ZIP de Unity que se instala por primera vez desde el launcher. Esta división mantiene un único mecanismo de activación para cada componente. [Instalación de Velopack](https://docs.velopack.io/packaging/installer) · [Fuentes de actualización](https://docs.velopack.io/integrating/update-sources) · [Firma de código](https://docs.velopack.io/packaging/signing)

## Integración con Sidney Harbour

La salida de distribución se genera con `Tools/release.ps1` en el proyecto Unity. Usa `SidneyGameBuilder.Release`, `SIDNEY_RELEASE` y `Builds/Release/windows/SidneyHarbor.exe`. El empaquetador lee la versión real de `version.txt`, incluye la estructura completa y comprueba el marcador de release y la ausencia de archivos privados. `Global.cmd`, `Builds/Windows/Play.cmd` y `Tools/update.ps1` pertenecen al flujo de desarrollo. La carpeta `Builds/Windows` puede contener la sesión del desarrollador.

La galería de Sidney Harbour utiliza el panorama de `Assets/Sidney/Resources/UI/Title/background.png` y el faro de `Assets/Sidney/Resources/UI/lobby_lighthouse.jpg` del juego. El campo opcional `Gallery` de cada título contiene los nombres visibles y las rutas a los recursos WPF. La fuente Quicksand se distribuye con su licencia en `site/assets`. El icono SH crema y oliva se creó para este launcher al encontrar vacía la configuración de iconos del jugador Unity.

## Comprobación de fallos de descarga y espacio

Desde PowerShell 7, estos comandos ejecutan una prueba HTTPS sobre loopback con una clave efímera. El servidor corta la conexión durante el cuerpo de la respuesta y el cliente de producción reintenta la descarga. La segunda comprobación simula una instalación que requiere más espacio del disponible y verifica que se conserva el registro de la versión activa.

```powershell
. .\Tools\Environment.ps1
& $Dotnet run --project Tests/ChannelChecks -c Release
```

## Resultado de la verificación en Windows

El instalador local probado el 11 de diciembre de 2026 es `artifacts/launcher-demo/site/downloads/SidneyHarbourSetup.exe`, versión `1.0.4`. Usa el canal de esta PC en `artifacts/launcher-demo/channel`. En una instalación limpia y sin elevación se verificaron el registro en aplicaciones de Windows, el acceso de Inicio y la apertura automática del launcher. Desde la primera pantalla se creó, eliminó y volvió a crear el acceso opcional del escritorio. Se reabrió la aplicación desde ese acceso, se instaló la build real `0.3.8` mediante **Install Game** y se abrió la ventana de Unity mediante **Play**.

Las pruebas de actualizaciones y recuperación de la tabla utilizaron el canal anterior en `artifacts/local/channel`, con el launcher en `.work/qa/app` y el juego en `.work/qa/game`.

| Prueba | Resultado observado |
| --- | --- |
| Instalación por usuario | Setup terminó con código 0, registró «Sidney Harbour» en HKCU y abrió su ventana. Se utilizó `--installto` en D: para la prueba. |
| Primera instalación y Play | **Install Game** descargó y extrajo la release real `0.3.7`, commit `21b7fe7a`. Apareció **Play** y abrió una ventana de Unity desde la carpeta activa. |
| Actualización obligatoria | **Update Game** preparó la release `0.3.8`, commit `ff3e60b5`, mientras A seguía abierta. Esperó a su cierre, cambió la versión activa y abrió Unity B. Los 196 archivos coincidieron en ruta y tamaño con la salida de release. También coincidió el SHA-256 del ejecutable y de `Assembly-CSharp.dll`. |
| Fallos y concurrencia | Se rechazaron un ZIP truncado y firmas alteradas de ambos manifiestos. La ausencia del feed bloqueó **Play** y mostró **Retry**. Terminar el launcher durante una descarga conservó A y permitió reintentar. Una segunda apertura por acceso directo dejó una sola ventana y un solo launcher. Pasaron las pruebas de transferencia HTTPS interrumpida y de espacio insuficiente. |
| Launcher y sitio | Velopack actualizó el launcher de `1.0.0` a `1.0.1` y después a `1.0.2`. Tras restaurar los feeds firmados, el launcher volvió a mostrar **Play** para `0.3.8`. En Edge se inspeccionó el diseño de escritorio y se comprobó el de 390 px sin desbordamiento, la apertura de la ayuda y la respuesta HTTP 200 del enlace al instalador. |
| Flujo del equipo | Pasaron `Tools/check_compile.ps1` para 434 fuentes del juego y 108 del editor, y las 27 comprobaciones de `Tools/test_no_curfew_clock.py`. El repositorio Unity terminó con el árbol Git limpio. |

Se descargó el instalador beta `1.0.5` desde el dominio público de Vercel y se verificó su SHA-256. En Windows 11 abrió el launcher desde una instalación nueva por usuario, creó los accesos de Inicio y escritorio, descargó el juego completo desde GitHub Releases y abrió la ventana de Unity `0.3.8` con **Play**. La prueba utilizó la PC de desarrollo y una unión de directorio hacia D: para los datos del juego. Quedan por comprobar el recorrido en otra PC y una sesión autenticada de juego en línea. La beta se distribuye sin firma de editor de Windows.

El mismo acceso del escritorio abrió la beta instalada y Velopack la actualizó desde el canal público a Monexus Launcher `1.1.0`. La biblioteca mostró únicamente Sidney Harbour, conservó el registro de la instalación del juego y **Play** abrió la misma build de Unity sin descargarla de nuevo. También se descargó el nuevo instalador desde el botón público y se comprobó su SHA-256. En una biblioteca de prueba con dos títulos, se verificaron el cambio de selección, la instalación independiente, la actualización de un solo juego y el rechazo del manifiesto firmado para otro título.
