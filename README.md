<p align="center"><img src="docs/banner.png" width="600" alt="Majin Unverum"></p>

# Majin Unverum

Gestor de mods para **DRAGON BALL Sparking! ZERO**, por **Majin**.
*English below.*

Descarga mods de GameBanana sin salir del programa, instálalos con los botones de 1 clic de la web, ordénalos por prioridad, guarda perfiles y mantenlos actualizados.

## Novedades respecto a Unverum

- Solo para Sparking! ZERO: más ligero y sin opciones de otros juegos.
- Tienda conectada a la API v11 de GameBanana, con destacados, novedades, más descargados, categorías, sonidos y búsqueda.
- Botones de 1 clic de GameBanana: si Majin Unverum ya está abierto, el mod entra en esa ventana.
- Elige qué archivos de un mod descargar. Si el mod ya estaba instalado, puedes reemplazarlo sin perder su posición.
- Detecta el juego automáticamente en cualquier biblioteca de Steam.
- **Nunca borra lo que no es suyo**: lo que hubiera en las carpetas de mods del juego se mueve a `Backups`.
- Avisa cuando dos mods sobrescriben el mismo archivo.
- Instala los plugins `.asi` y ofrece descargar el SparkingZERO Mod Loader si un mod lo necesita.
- Importa tus mods y perfiles de Sparking! ZERO desde el Unverum clásico.
- En español e inglés.
- Se actualiza solo desde las releases de este repositorio. El Unverum clásico ya no puede sobrescribirlo.
- **Cuida tu disco**: al pulsar Jugar solo escribe lo que ha cambiado, y si el juego está en el mismo disco los paks se enlazan sin copiarse.
- Todas las actualizaciones de mods en una sola ventana, con iconos en la lista para los mods actualizables o borrados de GameBanana.
- Los mods borrados van a la papelera de reciclaje.
- **La configuración de tus mods se conserva**: las carpetas de plugins se enlazan con el mod, así que lo que guardan con el juego abierto (por ejemplo CSS Organizer) se queda en el mod, también al actualizarlo.
- Los mods con varias descargas que el Unverum clásico repartió en varias carpetas se pueden agrupar en uno o mantener separados, y en ambos casos se actualizan bien.
- **Mis mods** muestra lo que ocupa cada mod y filtra por activos, desactivados, con actualización, no disponibles o sin vincular a GameBanana.
- **Libera espacio de las copias de seguridad**: detecta qué archivos de `Backups` ya están idénticos en tus mods y borra solo esos.
- No toca los mods mientras el juego está abierto.
- **Categorías**: ordena tus mods en carpetas de personajes y generales (mecánicas, mapas, interfaz, sonido...) arrastrando sus fotos, con un filtro que busca mientras escribes. Un mod puede estar en varias carpetas y cada carpeta cuenta cuántos mods tiene y cuántos están activos.
- **Rayos X**: mira dentro de cada mod para saber de qué personaje es o si trae escenarios, avisa de los mods activos que chocan entre sí (y cuál gana) y sugiere carpetas aprendiendo de cómo ordenas los tuyos.
- **Compartir tu lista**: todos tus mods o solo los activos, en un código que cabe en un mensaje de Discord o en un archivo `.majin`. Tu amigo lo abre y Majin Unverum le descarga lo que le falte y le crea un perfil con tu orden. Los mods que no están en GameBanana pueden ir de verdad en un zip junto con la lista.
- **Plantilla**: cada personaje de la pantalla de selección con sus trajes (del juego o de qué mod viene cada uno) y los mods que lo cambian. Avisa cuando dos mods activos traen el mismo traje o cambian el mismo personaje y con un clic te quedas con uno. Con el mod CSS Organizer (de Mastaklo) salen las imágenes de los personajes y de los trajes.
- **Historial**: cada cambio en tus mods (activar, desactivar, ordenar, instalar, borrar) se guarda por perfil; vuelve a como estaban en cualquier momento o deshaz el último cambio.
- **Tienda de mods**: se abre como la página del juego en GameBanana, marca lo NUEVO y ACTUALIZADO desde tu última visita, avisa de los mods que tienes con versión nueva (y los actualiza desde ahí), enseña lo que necesita cada mod, y guarda favoritos y autores que sigues en «★ Seguidos».
- **Descargas que no se rompen**: si GameBanana corta la conexión siguen desde donde iban, los archivos grandes bajan en varios trozos a la vez (unas 4 veces más rápido) y se comprueban con la suma de GameBanana.
- **Actualizaciones más fiables**: mira los archivos de la página y no solo los avisos de actualización, así que detecta versiones nuevas aunque el autor cambie el nombre del archivo.
- **Campo de visión (FOV)**: abre o cierra la cámara del juego con un deslizador que se imanta en los múltiplos de 10. Usa el mod SparkingFOV (de Zett, en Nexus Mods): si no lo tienes en el juego, la pestaña FOV te da el botón para descargarlo.
- **DLSS, FSR y FPS**: ajusta el fakekey2k's Upscaler sin su menú de F5: resolución de render (DLAA, Calidad, Equilibrado, Rendimiento o la que quieras, con la resolución real a la vista), DLSS o FSR, modelo de DLSS, generación de fotogramas y el límite de FPS del juego. Te avisa si algún mod deja el juego fijado a 60 FPS.
- **Slots de ReShade**: guarda el ReShade del juego (con sus presets, shaders, add-ons y los archivos de DLSS u OptiScaler) en slots con nombre y cambia de uno a otro, o a ninguno, con un clic.
- **Instalaciones con progreso**: al instalar o actualizar un mod sale una ventana con el archivo que se está descomprimiendo y una barra que avanza también dentro de los archivos grandes. Los .7z se descomprimen de una sola pasada.
- **Sabe qué no es un mod**: si arrastras o descargas un ReShade, un upscaler (DLSS, FSR, OptiScaler) o un inyector `.dll`, te avisa y no lo mete en la lista, porque va a mano junto al exe del juego (y luego se guarda con el botón ReShade). Si el archivo no trae nada instalable, pregunta antes de añadirlo.
- **Mods con forma de carpeta del juego** («merge with your root»): sus mods de UE4SS de `Binaries\Win64\Mods` se instalan también.
- **Nexus Mods**: pestaña para buscar y descargar mods de Nexus. Pega tu clave personal de API en Ajustes: con cuenta Premium se descargan directos y con cuenta gratuita el botón «Mod Manager Download» de la web los manda a Majin Unverum (enlaces `nxm://`, se devuelven a Vortex si los tenía). Busca sus actualizaciones y enlaza solo los que arrastras descargados a mano. La pestaña FOV descarga SparkingFOV desde Nexus.

## Descarga

Todo está en [Releases](https://github.com/MajinSander/Majin-Unverum/releases/latest). Hace falta Windows 10/11 de 64 bits.

- **`MajinUnverum.exe`** (recomendado): el instalador. Es el programa entero en un solo archivo, no hace falta nada más.
- `MajinUnverum-vX.Y.Z-standalone.zip`: lo mismo en una carpeta.
- `MajinUnverum-vX.Y.Z.zip`: la versión ligera, necesita el [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0).

## Instalación

1. Abre `MajinUnverum.exe`. Te ofrece instalarlo en `C:\Users\<tu usuario>\Majin Unverum`, con accesos directos en el escritorio y en el menú Inicio. Puedes cambiar la carpeta, o usarlo sin instalar desde donde esté.
2. En esa carpeta guardará tus mods, perfiles y ajustes.
3. Encontrará el juego solo; si no, pulsa **Configurar** y elige `SparkingZERO.exe`.

Se desinstala como cualquier programa, desde **Configuración > Aplicaciones > Aplicaciones instaladas**. Quita los mods que puso en el juego y te pregunta si quieres borrar también tus mods descargados o conservarlos.

Windows puede avisar de que es un programa que no conoce ("Windows protegió su PC"): pulsa **Más información** y **Ejecutar de todas formas**. Pasa con los programas que no llevan firma de pago.

Si venías de Sparking Unverum, Majin Unverum lee su configuración y tus mods tal cual.

## Uso rápido

- **Tienda de mods**: busca un mod y pulsa *Descargar*.
- **Mis mods**: marca los mods que quieras y arrástralos para ordenarlos; los de arriba tienen prioridad. Después pulsa **Jugar**.
- **Perfiles**: guarda distintas combinaciones de mods.
- **Categorías**: la pestaña fina al lado de la lista abre el organizador. Arrastra los mods a las carpetas y pulsa una carpeta para ver solo sus mods. En la lista normal, el filtro de arriba también deja elegir una carpeta.
- **Compartir**: el botón de arriba a la derecha crea el código de tu lista (y el zip con los mods que no están en GameBanana) o importa la de un amigo.
- **Plantilla**: la pestaña fina debajo de Categorías. Pulsa un personaje para ver sus trajes y sus mods.
- **FOV**: la pestaña fina más pequeña, debajo de Plantilla. Guarda y la próxima vez que abras el juego verás la cámara nueva.
- **DLSS**: la pestaña fina debajo de FOV. Con el juego cerrado, elige y guarda; se aplica al abrirlo.
- **ReShade**: el botón de arriba a la derecha, junto a Historial. Guarda el ReShade que tienes en un slot y elige cuál poner en el juego.
- **Historial**: el botón de arriba a la derecha muestra cada cambio con un botón para volver a ese momento.
- **Favoritos**: la estrella de cada mod de la tienda, o «Seguir» en su ficha para seguir a su autor; todo sale en el orden «★ Seguidos».
- **Ajustes**: idioma, actualizaciones, importar desde el Unverum clásico, agrupar mods, liberar espacio y quitar todos los mods del juego.

---

## English

Mod manager for **DRAGON BALL Sparking! ZERO**, by **Majin**.

Browse and download GameBanana mods inside the app, install them with the website's 1-click buttons, order them by priority, keep loadouts and get their updates.

- Sparking! ZERO only, GameBanana API v11 store, 1-click installs handed to the open window.
- Pick which files to download and replace installed mods in place.
- Finds the game in every Steam library.
- Never deletes what it didn't install, unknown files in the game mod folders are moved to `Backups`.
- Warns about mods overwriting each other, installs `.asi` plugins and offers to download the SparkingZERO Mod Loader when needed.
- Imports Sparking! ZERO mods and loadouts from the classic Unverum.
- Spanish and English.
- Self-updates from this repository's releases only.
- Easy on your disk: Play only writes what changed and hard links paks when the game is on the same drive.
- All mod updates in one window, icons for updatable or deleted mods, deleted mods go to the Recycle Bin.
- Mod settings are kept: plugin folders are linked to the mod, so what they save while the game runs (like CSS Organizer) stays in the mod, even after updating it.
- Mods with several downloads that the classic Unverum split into several folders can be merged into one or kept separate, both update correctly.
- My mods shows the size of each mod and filters by enabled, disabled, updatable, unavailable or not linked to GameBanana.
- Frees space in `Backups` by deleting only the files that are already identical in your mods.
- Doesn't touch the mods while the game is running.
- Categories: sort your mods into character and general folders by dragging their pictures, with a live text filter. A mod can be in several folders and each folder counts its mods and the enabled ones.
- X-ray: looks inside every mod to tell which character it is about or whether it brings stages, warns about enabled mods that clash (and which one wins) and suggests folders, learning from how you sort yours.
- Share your list: all your mods or only the enabled ones, as a code that fits in a Discord message or a `.majin` file. Your friend opens it and Majin Unverum downloads what is missing and creates a loadout with your order. Mods that aren't on GameBanana can really travel in a zip with the list.
- Roster: every character of the select screen with its costumes (of the game or from which mod) and the mods that change it. Warns when two enabled mods bring the same costume or change the same character, and one click keeps one. With the CSS Organizer mod (by Mastaklo) the pictures of characters and costumes are shown.
- History: every change to your mods (enable, disable, sort, install, delete) is kept per loadout; go back to any moment or undo the last change.
- Mod store: opens like the GameBanana page of the game, tags what is NEW or UPDATED since your last visit, shows installed mods with a newer version (and updates them from there), shows what each mod needs, and keeps favorites and followed authors in "★ Followed".
- Downloads that don't break: when GameBanana cuts the connection they go on from where they were, big files come in several pieces at once (about 4 times faster) and are checked against GameBanana's checksum.
- More reliable updates: the files of the page are compared, not only update posts, so new versions are found even when the author renames the file.
- Field of view (FOV): widen or narrow the game camera with a slider that snaps to multiples of 10. It uses the SparkingFOV mod (by Zett, on Nexus Mods): if it isn't in the game, the FOV tab gives you a button to download it.
- DLSS, FSR and FPS: set up fakekey2k's Upscaler without its F5 menu: render resolution (DLAA, Quality, Balanced, Performance or any value, showing the real size), DLSS or FSR, DLSS model, Frame Generation and the game's FPS limit. It warns when a mod keeps the game locked at 60 FPS.
- ReShade slots: keep the game's ReShade (presets, shaders, add-ons and DLSS or OptiScaler files) in named slots and switch between them, or to none, in one click.
- Installs with progress: installing or updating a mod shows the file being extracted and a bar that also moves inside big files. 7z archives are extracted in one pass.
- Knows what isn't a mod: a ReShade, an upscaler (DLSS, FSR, OptiScaler) or a `.dll` injector you drag in or download is not added to the list, with a warning, since it goes by hand next to the game's exe (then the ReShade button keeps it in a slot). Archives with nothing to install are only added if you say so.
- Mods packed like the game folder ("merge with your root"): their UE4SS mods in `Binaries\Win64\Mods` are installed too.
- Nexus Mods: a tab to search and download Nexus mods. Paste your personal API key in Settings: Premium accounts download directly, free accounts use the website's "Mod Manager Download" button, which hands the download to Majin Unverum (`nxm://` links, given back to Vortex if it had them). Updates are checked, and archives downloaded by hand and dragged in are linked to their page. The FOV tab downloads SparkingFOV from Nexus.

**Download:** from [Releases](https://github.com/MajinSander/Majin-Unverum/releases/latest) (Windows 10/11 x64). `MajinUnverum.exe` is the whole program in one file; the `-standalone` zip is the same in a folder; the small zip needs the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0).

**Install:** open `MajinUnverum.exe`: it offers to install itself in `C:\Users\<you>\Majin Unverum` with Desktop and Start menu shortcuts (or to run without installing). That folder keeps your mods, loadouts and settings. Uninstall it from Windows Settings > Apps. If Windows SmartScreen warns about it, click **More info** and **Run anyway**.

## Build

```
dotnet build SparkingUnverum.sln -c Release
```

`build.ps1` creates `MajinUnverum.exe` and both release zips.

## License

GPL-3.0, see [LICENSE](LICENSE).
