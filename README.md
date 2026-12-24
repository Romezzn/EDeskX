<picture>
  <source media="(prefers-color-scheme: dark)" srcset="marca/edeskx-logo-oscuro.svg">
  <img src="marca/edeskx-logo-claro.svg" alt="EDeskX" height="96">
</picture>

# EDeskX

Editor visual para sustituir la interfaz del escritorio de Windows: barras, dock animado, widgets flotantes y lanzador de apps.

- **Compilar la primera vez:** `compilar.cmd` (Windows 11 y el SDK de .NET 10)
- **Abrir:** `app\EDeskX.exe`
- **Volver a Windows:** el botón del editor, `Ctrl+Alt+F12`, o `RESTAURAR-WINDOWS.cmd`

| Atajo | Acción |
|---|---|
| `Ctrl+Alt+F10` | Abrir el editor |
| `Ctrl+Alt+F11` | Abrir el lanzador de apps |
| `Ctrl+Alt+F12` | Devolver el escritorio de Windows |

En el editor: arrastra widgets a los paneles, arrastra el fondo de un panel a otro borde (o al centro, para dejarlo flotante),
`Ctrl+rueda` amplía, `Ctrl+Z` / `Ctrl+Y` deshacen y rehacen, `Ctrl+D` duplica y `Supr` elimina.

## Bandeja integrada

El widget **Iconos de la bandeja** muestra los iconos reales de las apps, con sus clics y menús. De entrada quedan a la vista los
mismos que en Windows y el resto tras la flecha; se cambia en el editor, con el escritorio activo, en «Siempre a la vista».

EDeskX recibe los avisos de las apps y los reenvía siempre a Explorer, así que la bandeja de Windows sigue completa al desactivarlo.
Las apps abiertas como administrador pueden no aparecer hasta que se reinicien. «Ver barra de Windows» sigue disponible como widget.

### Programas de fondos animados

Al abrirse, EDeskX pide a los programas que vuelvan a registrar su icono de la bandeja, con el mismo aviso que da Windows cuando se reinicia
Explorer. A Wallpaper Engine y similares no se lo envía, porque reaccionan rehaciendo el fondo. A cambio, su icono solo sale en la bandeja
de EDeskX si se abren después que él.

## Cristal líquido (tema principal)

La plantilla **Liquid Glass** lleva a los paneles el cristal de Monix: curva y separa los colores del fondo en los bordes, brilla, y al hacer clic salen ondas.

- En cada panel, grupo **Cristal líquido**: activarlo, desenfoque, refracción y corrientes (con 0 se queda quieto y gasta menos). El color de **Fondo** hace de tinte.
- **Procesador, Memoria, Batería y Volumen** pueden mostrarse como nivel líquido. En paneles de 90 o más de grosor son esferas.
- El **lanzador** también puede ser de cristal, a pantalla completa o compacto (Ajustes generales).
- El cristal muestra el **fondo de escritorio** (también si es animado), no las ventanas que tenga detrás.
- Si la tarjeta gráfica no puede dibujarlo, se usa el desenfoque normal. Para forzarlo: variable de entorno `EDESKX_SIN_CRISTAL=1`.
- Código: `src/Glass.cs` (motor Direct3D 11 y captura del fondo) y `src/glass.hlsl`, adaptado del de Monix (licencia MIT).

### Lo que se ve a través

El cristal enseña lo que tiene detrás de verdad: el fondo y también las ventanas que pasan por debajo (`src/Behind.cs`). Windows no permite
leerlo, así que se recompone con las miniaturas en vivo de esas ventanas; al moverlas pueden ir unas centésimas por detrás. Las que piden no
salir en capturas (vídeo protegido, gestores de contraseñas) no se ven a través. El lanzador a pantalla completa enseña solo el fondo.
*Oscurecer lo claro* decide cuánto se apagan los fondos claros para que el texto se lea: a 0, el cristal no los toca.

## Márgenes

Paneles y widgets tienen `margin` y `padding` por cada lado, en *Márgenes*: en el recuadro o escritos como en CSS (`8`, `8 12`,
`8 12 4 12`). Las flechas arriba y abajo cambian de 1 en 1, y con Mayús de 10 en 10. Lo seleccionado se señala en el lienzo: margin en
naranja, padding en verde. El `padding` de un panel va por dentro de su grosor. Al llevar un panel a otro borde, sus márgenes giran con él.

## Vistas previas

Al posar el ratón en un icono del dock salen sus ventanas en directo (`src/Previews.cs`); un clic lleva a la que se pulse. En Firefox, Edge,
Chrome y similares, cada pestaña sale por separado (`src/Browsers.cs`). Si hay más de las que se indiquen en *Vistas previas*, se ven solo los
iconos y, al señalar uno, su imagen.

El navegador solo dibuja la pestaña que está delante, así que la imagen de las demás es la última que tuvieron mientras se usaban. Esas
imágenes se quedan en la memoria, se olvidan al cerrar la pestaña o EDeskX, y de las ventanas privadas no se guardan. Las pestañas se leen con la
accesibilidad de Windows; con *Separar las pestañas del navegador* apagado, no se consulta nada.

## Anclar arrastrando

Se pueden arrastrar al dock accesos directos, programas, carpetas, archivos y aplicaciones del menú Inicio o del lanzador (`src/Drops.cs`). Una raya
azul indica dónde quedará; lo que ya estaba se mueve. De los accesos directos se guarda una copia en `~/.edeskx/accesos`, y el original no se toca.

## Avisos en los iconos

Los iconos del dock muestran los avisos de cada aplicación (`src/Badges.cs`), con tres fuentes:

- **Punto**: una ventana pide atención, lo mismo que haría parpadear su icono en la barra de Windows. No necesita permiso.
- **Número del título**: aplicaciones que lo ponen delante, como «(3) WhatsApp». No necesita permiso.
- **Notificaciones de Windows** sin ver. Necesita tu permiso (*Configuración → Privacidad y seguridad → Notificaciones*), que EDeskX pide una
  vez y se puede dar después desde el editor. Solo se mira de qué aplicación son; el texto, únicamente si activas verlo al pasar el ratón.
  No se guarda en disco ni sale del equipo.

Cuentan las que llegan con EDeskX abierto; al usar la aplicación se dan por vistas. En *Avisos* se eligen color, tamaño, esquina, salto y qué aplicaciones avisan; también se silencian
con el botón derecho sobre el icono.

## Lanzador de apps

Reparte las aplicaciones en carpetas por sí solo (juegos, internet, multimedia, desarrollo…). Arriba hay un filtro por carpeta y el buscador.

- **Teclado:** escribir busca · flechas e Intro para abrir · Tab cambia de filtro · Esc vuelve atrás.
- **Clic derecho en una app:** favorita, anclar al dock, mover a otra carpeta (o a una nueva) y ocultar.
- Los paquetes con tres o más herramientas van en subcarpetas; los manuales y enlaces web, en **Manuales y webs**.
- Tus cambios se guardan en `%USERPROFILE%\.edeskx\lanzador.json`. Las reglas de reparto están en `src/Folders.cs`.

## Pulsar los botones del dock

El lanzador y los demás botones se aplastan como gelatina al pulsarlos y tiemblan al soltar, sin moverse de su sitio.
Se cambia en cada botón, en **Iconos → Efecto al pulsarlo**. Las aplicaciones usan **Animaciones → Efecto al abrir una app**, donde también está *Gelatina*.

## Finalizar un programa

Clic derecho en un icono del dock → **Finalizar proceso** (`src/Killer.cs`). Lo cierra al momento aunque no responda, sin guardar nada. Incluye los
demás procesos del mismo programa que dependan de él, pero no otros programas que haya abierto. También sale en las aplicaciones ancladas que siguen
funcionando de fondo sin ventana. Si el programa se abrió como administrador, Windows pide permiso. En el Explorador y en EDeskX no aparece.

## Animaciones de ventanas

Se eligen en **Ajustes generales → Animaciones de ventanas**, junto con su duración.

- **Al esconder y recuperar:** *Genio* (la ventana se estira y se cuela por su icono del dock), *Encoger* o *Ninguno*.
- **Al abrir:** *Crecer* desde el icono, *Genio* o *Ninguno*.

Valen para cualquier programa, se minimice como se minimice. En pantallas sin dock, la ventana se encoge o crece en su sitio.
Al cerrar no hay animación: la ventana desaparece antes de poder dibujarla. Tampoco la hay en juegos a pantalla completa.

La ventana se captura y se dibuja deformada con la tarjeta gráfica (`src/Warp.cs`, `src/warp.hlsl`), mientras la real espera oculta
(`src/WindowFx.cs`). Si EDeskX se cerrara a medias, el vigilante la devuelve a la vista.

Para ocultarla se usa una función de Windows sin documentar. Con cada versión nueva de Windows, EDeskX la prueba primero en un proceso
aparte: si falla o provoca un cierre, no la usa y pasa al plan B, que hace la ventana transparente con funciones oficiales. En ese caso
sale un aviso en *Animaciones de ventanas*, con un botón para volver a comprobarlo. Algunos programas no admiten el plan B y se abren de golpe.

## Entrar directamente en tu escritorio

En **Ajustes generales → Al iniciar sesión en Windows → Entrar directamente en mi escritorio**. Abre EDeskX con doble clic para cambiarlo.

- Cambia el valor `Shell` de tu usuario (`HKCU\Software\Microsoft\Windows NT\CurrentVersion\Winlogon`) a `EDeskX.exe --inicio, explorer.exe`.
  Explorer sigue en la lista: si EDeskX falta o falla, se entra en el escritorio normal. No afecta a otros usuarios.
- Un telón oscuro cubre las pantallas mientras se colocan los paneles; se retira solo aunque algo falle.
- Si un arranque no llega a completarse, la opción se desactiva sola en el siguiente.
- `RESTAURAR-WINDOWS.cmd` también la desactiva. Hazlo antes de mover o borrar esta carpeta.

## Por qué es reversible

EDeskX no modifica archivos de Windows ni sustituye `explorer.exe`. Solo oculta la barra de tareas y activa su auto-ocultar,
guardando antes el valor original en `%USERPROFILE%\.edeskx\estado-original.json`.

- Al activar, si no confirmas en 15 segundos, se revierte solo.
- Un segundo proceso `EDeskX.exe` vigila al principal y restaura la barra si este se cierra de golpe.
- Si el equipo se apaga de repente con EDeskX activo, la barra puede quedar en modo auto-ocultar: ejecuta `RESTAURAR-WINDOWS.cmd`.

El diseño se guarda en `%USERPROFILE%\.edeskx\config.json`. Para desinstalar: restaura, desmarca «Iniciar con Windows» y borra esta carpeta y `.edeskx`.

## Desarrollo

`compilar.cmd` (necesita el SDK de .NET 10). Autoprueba: `app\EDeskX.exe --selftest <carpeta> [Inferior|Izquierda|Superior|Derecha|Plantillas|Bandeja]`;
las partes son independientes y se pueden lanzar a la vez. `Bandeja` necesita EDeskX desactivado.

## Licencia

[MIT](LICENSE). El cristal líquido (`src/Glass.cs` y `src/glass.hlsl`) está adaptado de [Monix](https://github.com/Romezzn/Monix), también MIT.
