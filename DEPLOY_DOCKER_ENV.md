# Backend Docker deployment config

Esta guia deja un precedente de configuracion para contenedores backend en VPS.

## Regla base

No guardar secretos en Dockerfile ni en `appsettings*.json` del repo.
Todo valor sensible o de entorno debe inyectarse por variables de entorno al ejecutar el contenedor.

## Variables requeridas en runtime

- `ASPNETCORE_ENVIRONMENT`
- `ConnectionStrings__DefaultConnection`
- `JwtSettings__SecretKey`
- `JwtSettings__Issuer`
- `JwtSettings__Audience`
- `Cors__AllowedOrigins__0`
- `Cors__AllowedOrigins__1`
- `Cors__AllowedOrigins__2`
- `Cors__AllowedOrigins__3`

Puede agregarse `Cors__AllowedOrigins__N` para mas origenes.

## Variables opcionales

- `Seguridad__SuperAdminsPermitidos`: correos que pueden tener el rol SuperAdmin, separados por coma
  (`uno@x.com,dos@x.com`). Los workflows de develop y release la llenan desde la variable `SUPERADMINS_PERMITIDOS`
  del repositorio (Settings → Secrets and variables → Actions → Variables) y, si no existe, con los correos por
  defecto del propio workflow. Sin lista, igual rige el maximo de 3 SuperAdmin; con lista, solo esos correos pueden serlo.
  En local se usa el arreglo `Seguridad:SuperAdminsPermitidos` de `appsettings.json`.
- `Seguridad__IngresosPorMinuto` (30 por defecto): ingresos por minuto que acepta cada IP en el login.
- `Sesion__InactividadMinutos` (30 por defecto): minutos sin actividad antes de cerrar la sesion.

## Origenes CORS usados actualmente

- `http://38.250.161.89:3001` (frontend develop)
- `http://38.250.161.89:3002` (frontend release/qa)
- `http://38.250.161.89:3000` (frontend prod)
- `http://localhost:5173` (local dev)

## Puertos backend por entorno

- Dev: `5091 -> 8080`
- Release/QA: `5092 -> 8080`
- Prod: `5090 -> 8080`

## Ejemplo de run (sin secretos reales)

```bash
docker run -d \
  -p 5091:8080 \
  --name galeriaapi-dev \
  --restart unless-stopped \
  -e ASPNETCORE_ENVIRONMENT=Development \
  -e ConnectionStrings__DefaultConnection="<DB_CONNECTION_STRING>" \
  -e JwtSettings__SecretKey="<JWT_SECRET>" \
  -e JwtSettings__Issuer="<JWT_ISSUER>" \
  -e JwtSettings__Audience="<JWT_AUDIENCE>" \
  -e Cors__AllowedOrigins__0="http://38.250.161.89:3001" \
  -e Cors__AllowedOrigins__1="http://38.250.161.89:3002" \
  -e Cors__AllowedOrigins__2="http://38.250.161.89:3000" \
  -e Cors__AllowedOrigins__3="http://localhost:5173" \
  <backend_image_tag>
```

## CI/CD

Los workflows de backend ya despliegan por entorno y puerto.
Asegurar que secrets de GitHub esten configurados por environment.
