# Seguridad

## Cómo informar de una vulnerabilidad

No abras una incidencia pública. Usa **Security → Report a vulnerability**
en este repositorio (aviso privado de GitHub). Indica la versión, los pasos
para reproducirlo y, si es posible, un archivo de ejemplo.

## Compromisos

- GEBECAD no recopila telemetría ni datos personales.
- Funciona sin conexión. La **única** conexión a Internet se produce cuando el
  usuario pulsa **Ayuda → Buscar actualizaciones**, y se hace solo con
  `github.com` por HTTPS.
- Las actualizaciones se instalan únicamente si su firma digital (ECDSA P-256)
  coincide con la clave pública incluida en la aplicación.
- Los archivos abiertos se tratan como datos no confiables y se validan antes
  de cargarlos. No contienen ni ejecutan código.
- No necesita permisos de administrador.
