# Instalador, icono en el escritorio y logo — diseño corto

**Fecha:** 2026-12-01 · **Estado:** aprobado por el usuario · **Versión:** 0.2.0

- **Por qué:** el usuario quiere instalar sin descomprimir a mano, con icono en el escritorio y el logo del proyecto.
- **Qué:** instalador Inno Setup `GebeCAD-Setup-<v>.exe`, solo para el usuario, sin administrador, en `%LocalAppData%\GebeCAD` (la misma carpeta que usa el actualizador). Icono en escritorio (casilla marcada por defecto) y menú Inicio; desinstalable desde Windows. Logo del usuario como icono de la app, del lanzador y del instalador.
- **No objetivos:** quitar el aviso de SmartScreen (requiere certificado de pago o Microsoft Store; decisión aplazada por el usuario, 2026-12-01).
- **Enfoques:** Inno Setup (elegido: gratuito, per-user, compila en GitHub Actions) frente a MSIX (exige firma de confianza para instalarse) y frente a que el lanzador cree el acceso directo (sin desinstalador).
- **Decisiones de Claude:** el instalador no rebaja una versión más nueva llegada por el botón de actualizar; al desinstalar se borran `versions/`, `current.txt` y `previous.txt`, pero no los registros ni los proyectos del usuario; el instalador no lleva firma ECDSA propia (se descarga a mano desde Releases, igual que el zip).
