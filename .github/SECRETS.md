# GitHub Secrets requeridos (Backend)

Configura estos secrets por Environment en GitHub:

- `DEVELOP`
  - `SSH_HOST`
  - `SSH_USER`
  - `SSH_PRIVATE_KEY`
  - `DB_CONNECTION_STRING_DEVELOP`
  - `JWT_SECRET_KEY_DEVELOP`
  - `JWT_ISSUER_DEVELOP`
  - `JWT_AUDIENCE_DEVELOP`

- `RELEASE`
  - `SSH_HOST`
  - `SSH_USER`
  - `SSH_PRIVATE_KEY`
  - `DB_CONNECTION_STRING_RELEASE`
  - `JWT_SECRET_KEY_RELEASE`
  - `JWT_ISSUER_RELEASE`
  - `JWT_AUDIENCE_RELEASE`

- `PROD`
  - `SSH_HOST`
  - `SSH_USER`
  - `SSH_PRIVATE_KEY`
  - `DB_CONNECTION_STRING_PROD`
  - `JWT_SECRET_KEY_PROD`
  - `JWT_ISSUER_PROD`
  - `JWT_AUDIENCE_PROD`

## Recomendaciones

- Usa claves JWT de al menos 64 caracteres.
- No guardes passwords reales en `appsettings.Development.json`.
- Si una credencial estuvo en git, rótala inmediatamente.
- Mantén `DB_CONNECTION_STRING_*` y `JWT_SECRET_KEY_*` solo en Secrets de GitHub.
