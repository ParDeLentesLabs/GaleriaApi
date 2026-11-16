# HU-2 - Modulo de Accesos (Implementacion Paso a Paso)

## 1) Objetivo

Implementar un modulo `/accesos` escalable para administrar roles, permisos, usuarios y asignacion de galerias por usuario.

Reglas de negocio clave:

- La asignacion de galerias es por usuario, no por rol.
- Debe existir un administrador principal (super admin) no eliminable.
- El administrador principal tiene acceso a todas las galerias.
- Otros administradores solo administran galerias asignadas.
- Moderador puede crear usuarios y editar roles bajo limites.
- Analista solo opera modulos funcionales (sin acceso a accesos/config avanzada).
- Lector es solo lectura (ver/descargar), sin mutaciones.

---

## 2) Alcance funcional por rol

### Administrador principal (SuperAdmin)

- Gestion total de usuarios, roles y permisos.
- Gestion total de asignacion de galerias para cualquier usuario.
- Acceso global a todas las galerias.
- No se puede eliminar ni desactivar por flujo normal.

### Administrador (AdminGaleria)

- Gestion de usuarios dentro de sus galerias.
- Acceso a modulos habilitados para administracion operativa.
- No puede otorgar alcance global ni modificar SuperAdmin.

### Moderador

- Crear usuarios.
- Editar rol asignado (respetando restricciones).
- Operar modulos habilitados.
- Sin configuracion avanzada global.

### Analista

- Acceso a modulos de mantenimiento/gestion funcional.
- Sin acceso a Accesos ni configuraciones avanzadas.

### Lector

- Misma cobertura de vistas que Analista.
- Solo lectura y exportacion.
- Sin crear/editar/eliminar/importar.

---

## 3) Modelo de datos propuesto

## 3.1 Tablas base

- `Roles`
- `Permisos`
- `RolPermisos`
- `UsuarioRoles`
- `UsuarioPermisos` (override opcional)
- `UsuarioGaleria` (asignacion por usuario)
- `AuditoriaSeguridad`

## 3.2 Campos recomendados (minimo)

### Usuario

- `UsuarioId` (PK)
- `Email`
- `NombreUsuario`
- `Estado`
- `IsSuperAdmin` (bit)
- `IsProtectedSystemUser` (bit)
- `FechaCreacion`

### UsuarioGaleria

- `UsuarioId` (FK)
- `EmpresaId` (FK)
- `Activo` (bit)
- `FechaCreacion`
- PK compuesta (`UsuarioId`, `EmpresaId`)

### Roles

- `RoleId` (PK)
- `Name` (Administrador, Moderador, Analista, Lector)
- `Description`
- `IsSystemRole` (bit)

### Permisos

- `PermisoId` (PK)
- `Codigo` (ej: `accesos.roles.write`)
- `Modulo`
- `Accion` (read/create/update/delete/export/assign)
- `Descripcion`

---

## 4) Matriz de permisos inicial sugerida

### Accesos

- SuperAdmin: `read/create/update/delete/assign`
- AdminGaleria: `read/update` (acotado por galeria)
- Moderador: `read/create/update-role` (acotado)
- Analista: `none`
- Lector: `none`

### Modulos funcionales (Mantenimiento/Comprobantes/Reportes)

- SuperAdmin/AdminGaleria/Moderador/Analista: segun modulo
- Lector: `read/export`

### Restricciones globales

- Lector nunca puede mutar datos.
- Moderador no puede asignar `IsSuperAdmin`.
- AdminGaleria no puede administrar usuarios fuera de sus galerias.

---

## 5) Reglas de negocio (backend)

- Debe existir exactamente 1 SuperAdmin activo.
- No permitir eliminar/desactivar al SuperAdmin protegido.
- No permitir auto-desasignacion que deje al sistema sin SuperAdmin.
- Todo acceso a datos debe filtrar por galerias asignadas (excepto SuperAdmin).
- Toda mutacion de seguridad debe auditarse.

---

## 6) APIs recomendadas

## 6.1 Roles y permisos

- `GET /api/accesos/roles`
- `POST /api/accesos/roles`
- `PUT /api/accesos/roles/{id}`
- `GET /api/accesos/roles/{id}/permisos`
- `PUT /api/accesos/roles/{id}/permisos`

## 6.2 Usuarios

- `GET /api/accesos/usuarios`
- `POST /api/accesos/usuarios`
- `PUT /api/accesos/usuarios/{id}`
- `PUT /api/accesos/usuarios/{id}/rol`

## 6.3 Galerias por usuario

- `GET /api/accesos/usuarios/{id}/galerias`
- `PUT /api/accesos/usuarios/{id}/galerias` (set completo)
- `POST /api/accesos/usuarios/{id}/galerias/{empresaId}`
- `DELETE /api/accesos/usuarios/{id}/galerias/{empresaId}`

## 6.4 Auditoria

- `GET /api/accesos/auditoria`

---

## 7) UI propuesta para /accesos

## 7.1 Pestaña Roles

- Lista de roles.
- Descripcion de mision por rol.
- Matriz de permisos por modulo/accion.

## 7.2 Pestaña Usuarios

- Lista con filtros por rol, estado y galeria.
- Crear usuario.
- Cambio de rol con validaciones.

## 7.3 Pestaña Galerias por usuario

- Selector multiple de galerias por usuario.
- Vista especial para SuperAdmin (global).

## 7.4 Pestaña Auditoria

- Historial de cambios de rol, permisos y galerias.

---

## 8) Implementacion tecnica paso a paso

### Paso 1: Migraciones y seed base

1. Crear/validar tabla `UsuarioGaleria`.
2. Agregar flags `IsSuperAdmin` e `IsProtectedSystemUser` en `Usuario`.
3. Crear seed de roles base: Administrador, Moderador, Analista, Lector.
4. Crear seed de permisos base.
5. Marcar el primer admin principal como `IsSuperAdmin=1` y `IsProtectedSystemUser=1`.

### Paso 2: Repositorios y SPs

1. Ajustar listados por usuario para usar `UsuarioGaleria`.
2. Mantener compatibilidad temporal con `Usuario.EmpresaId` si aplica.
3. Crear metodos para set/assign/revoke de galerias por usuario.

### Paso 3: Authorization policies

1. Definir policies por permiso.
2. Agregar handler para evaluacion por galeria.
3. Centralizar regla `IsSuperAdmin` para bypass controlado.

### Paso 4: Endpoints de Accesos

1. Exponer endpoints de roles/permisos/usuarios/galerias.
2. Validar restricciones de negocio en cada endpoint.
3. Registrar auditoria por cada mutacion.

### Paso 5: Frontend /accesos

1. Construir tabs del modulo.
2. Conectar endpoints reales.
3. Ocultar acciones no permitidas por rol.
4. Bloquear botones de mutacion para Lector.

### Paso 6: Integracion de login + empresa activa

1. Login -> select empresa -> confirmar empresa.
2. Guardar galeria activa en contexto global.
3. Backend profile debe devolver empresa de contexto activo (token claim `empresa_id`).

### Paso 7: Pruebas

1. Unit tests de policies y reglas de negocio.
2. Integration tests de endpoints de accesos.
3. E2E por rol (SuperAdmin/AdminGaleria/Moderador/Analista/Lector).

### Paso 8: Deploy

1. Backend con env vars de CORS + DB + JWT.
2. Frontend con `.env.production` por entorno antes de build.
3. Verificar preflight CORS y login real post-deploy.

---

## 9) Criterios de aceptacion

- Un SuperAdmin no eliminable existe y se mantiene.
- Usuarios pueden tener multiples galerias asignadas.
- Admin no principal queda acotado por galerias asignadas.
- Lector no puede mutar datos bajo ninguna ruta.
- UI y API bloquean acciones no autorizadas.
- Auditoria registra cambios de seguridad.

---

## 10) Riesgos y mitigaciones

- Riesgo: elevacion de privilegios por endpoint sin policy.
  - Mitigacion: tests de autorizacion por endpoint + review de policies.

- Riesgo: inconsistencia rol/permisos entre frontend y backend.
  - Mitigacion: backend como fuente de verdad, frontend solo refleja.

- Riesgo: perdida de acceso por mala asignacion de galerias.
  - Mitigacion: validacion transaccional y rollback.

---

## 11) Checklist de cierre

- [ ] Migraciones aplicadas en dev/release/prod.
- [ ] Seed de roles/permisos versionado.
- [ ] SuperAdmin protegido confirmado.
- [ ] Endpoints de accesos operativos.
- [ ] UI /accesos conectada a backend.
- [ ] Pruebas unitarias e integracion en verde.
- [ ] CORS y URLs por entorno validadas.
- [ ] Auditoria activa y consultable.

---

## 12) Estado actual real de BD (GaleriaDev)

Snapshot validado en SQL Server (GaleriaDev):

- Tablas clave existentes: `Usuario`, `Empresa`, `UsuarioEmpresa`, `Roles`, `Permisos`, `RolPermisos`, `UsuarioRoles`, `UsuarioPermisos`.
- Procedimientos existentes (HU-2 relevantes):
  - `sp_Empresa_ListarPorUsuario`
  - `sp_Usuario_TieneAccesoEmpresa`
  - `sp_UserRoles_ListarPorUsuario`
  - `sp_UsuarioRoles_Insertar`
  - `sp_UsuarioPermisos_Insertar`

### 12.1 Conteos actuales

- `Usuario`: 9
- `Empresa`: 5
- `UsuarioEmpresa`: 5
- `Roles`: 8
- `Permisos`: 3
- `RolPermisos`: 0
- `UsuarioRoles`: 8
- `UsuarioPermisos`: 6

### 12.2 Integridad y constraints actuales

- FK existentes:
  - `Usuario.EmpresaId -> Empresa.EmpresaId`
  - `UsuarioEmpresa.UsuarioId -> Usuario.UsuarioId`
  - `UsuarioEmpresa.EmpresaId -> Empresa.EmpresaId`
  - `Permisos.ModuloId -> Modulos.ModuloId`
- PK/UK relevantes:
  - `UsuarioEmpresa` ya tiene PK compuesta (`UsuarioId`, `EmpresaId`).
  - `RolPermisos` tiene UK (`RolId`, `PermisoId`).
  - `Roles.Name` es unico.
  - `Empresa.Ruc` es unico.
- FKs faltantes (brecha):
  - `UsuarioRoles.UsuarioId -> Usuario.UsuarioId`
  - `UsuarioRoles.RolId -> Roles.RoleId`
  - `UsuarioPermisos.UsuarioId -> Usuario.UsuarioId`
  - `UsuarioPermisos.PermisoId -> Permisos.PermisoId`
  - `RolPermisos.RolId -> Roles.RoleId`
  - `RolPermisos.PermisoId -> Permisos.PermisoId`

### 12.3 Modelo real vs modelo objetivo (brecha)

- Ya existe multiempresa por usuario con `UsuarioEmpresa` y SPs con fallback a `Usuario.EmpresaId`.
- Aun NO existen en `Usuario`:
  - `IsSuperAdmin`
  - `IsProtectedSystemUser`
- Aun NO existe en `Roles`:
  - `IsSystemRole`
- `Permisos` actualmente no tiene modelo rico de codigo/accion/modulo textual.
  - Solo: `PermisoId`, `Nombre`, `Descripcion`, `ModuloId`, `Habilitado`.
- Catalogo de roles actual mezcla roles legacy y nuevos (`Admin`, `Manager`, `Owner`, `Tenant`, `Support`, `AdministradorGaleria`, etc.).
- `RolPermisos` esta vacia, por lo que hoy predomina asignacion directa en `UsuarioPermisos`.

### 12.4 Hallazgos de datos

- No se detectaron orfandades actuales en `UsuarioRoles` ni `UsuarioPermisos`.
- No se detectaron duplicados (`UsuarioRoles`, `UsuarioPermisos`, `RolPermisos`).
- Existe un usuario con acceso a multiples empresas (`UsuarioId=16` con 5 empresas en `UsuarioEmpresa`).
- Varios usuarios tienen `Usuario.EmpresaId = NULL`, reforzando que `UsuarioEmpresa` ya es el mecanismo real de alcance.

---

## 13) Plan de implementacion aterrizado (sobre estado real)

### Fase A - Endurecer integridad (sin romper API)

1. Agregar FKs faltantes en tablas puente (`UsuarioRoles`, `UsuarioPermisos`, `RolPermisos`).
2. Agregar indices recomendados:
   - `UsuarioRoles(UsuarioId, RolId)` (si no existe).
   - `UsuarioPermisos(UsuarioId, PermisoId)` (si no existe).
3. Mantener `sp_UsuarioRoles_Insertar` como insercion idempotente.
4. Hacer `sp_UsuarioPermisos_Insertar` idempotente (ahora no valida existencia).

### Fase B - SuperAdmin protegido

1. Agregar en `Usuario`:
   - `IsSuperAdmin bit NOT NULL DEFAULT(0)`
   - `IsProtectedSystemUser bit NOT NULL DEFAULT(0)`
2. Migrar 1 usuario admin principal (definido por negocio) a:
   - `IsSuperAdmin = 1`
   - `IsProtectedSystemUser = 1`
3. Agregar reglas backend:
   - impedir eliminar/desactivar protegido
   - impedir dejar el sistema sin SuperAdmin activo

### Fase C - Normalizar roles/permisos

1. Definir catalogo objetivo de roles HU-2:
   - `SuperAdmin`, `AdminGaleria`, `Moderador`, `Analista`, `Lector`.
2. Mantener temporalmente roles legacy y mapearlos en capa aplicacion.
3. Poblar `RolPermisos` con matriz minima HU-2.
4. Migrar gradualmente de permisos directos (`UsuarioPermisos`) a herencia por rol + override puntual.

### Fase D - Endpoints de Accesos

1. Exponer CRUD de roles/permisos/usuarios/galerias.
2. Aplicar policies por permiso + filtro por galerias asignadas.
3. Mantener `Usuario.EmpresaId` solo como compatibilidad temporal.

### Fase E - UI /accesos

1. Roles + matriz permisos.
2. Usuarios + asignacion de rol.
3. Galerias por usuario (set completo e incremental).
4. Bloqueo de acciones por rol y estado protegido.

---

## 14) SQL incremental sugerido (idempotente)

Notas:

- Ejecutar primero en dev.
- Verificar existencia previa de columnas/constraints/indices.
- Ejecutar dentro de transaccion en ventanas de mantenimiento.
- Script versionado Fase A:
  - `Database/Scripts/20260325_HU2_FASE_A_INTEGRIDAD.sql`

Checklist SQL:

1. `ALTER TABLE Usuario ADD IsSuperAdmin ...` (solo si no existe).
2. `ALTER TABLE Usuario ADD IsProtectedSystemUser ...` (solo si no existe).
3. `ALTER TABLE Roles ADD IsSystemRole ...` (solo si no existe).
4. Crear FKs faltantes en `UsuarioRoles`, `UsuarioPermisos`, `RolPermisos` (solo si no existen).
5. Ajustar `sp_UsuarioPermisos_Insertar` a patron `IF NOT EXISTS ... INSERT`.
6. Seed de rol `SuperAdmin` y permisos base HU-2 (upsert, no insert ciego).

Orden recomendado de ejecucion inmediata:

1. Ejecutar `Database/Scripts/20260325_HU2_FASE_A_INTEGRIDAD.sql` en `GaleriaDev`.
2. Validar creacion de FKs e indices con query de inventario.
3. Probar `sp_UsuarioPermisos_Insertar` en caso repetido (debe devolver el mismo `UsuarioPermisoId`).
4. Recien luego avanzar a Fase B (flags de SuperAdmin protegido).

Scripts Fase B (ya preparados):

1. `Database/Scripts/20260325_HU2_FASE_B_FLAGS_SUPERADMIN.sql`
2. `Database/Scripts/20260325_HU2_FASE_B_ASIGNAR_SUPERADMIN.sql`
3. `Database/Scripts/20260325_HU2_FASE_B_REGLAS_PROTECCION.sql`

Script Fase C (preparacion ejecutada en dev):

1. `Database/Scripts/20260325_HU2_FASE_C_FLAGS_ROL.sql`
2. `Database/Scripts/20260325_HU2_FASE_C_SEED_ROLES_PERMISOS.sql`

Estado de ejecucion en dev (GaleriaDev):

- Fase A: ejecutada y validada.
- Fase B paso 1 (columnas): ejecutada y validada.
- Fase B paso 2 (marcar usuario protegido): ejecutada con `admin.local@example.com` (UsuarioId=4).
- Fase B paso 3 (reglas de proteccion SQL): ejecutada y validada.
- Preparacion Fase C: `Roles.IsSystemRole` ejecutada y validada.
- Fase C seed: ejecutada y validada (roles objetivo + permisos `Accesos.*` + matriz en `RolPermisos`).
- Fase D (inicio): endpoints de lectura implementados en API:
  - `GET /api/accesos/roles`
  - `GET /api/accesos/usuarios`
- Fase D (mutaciones iniciales):
  - `POST /api/accesos/usuarios/{usuarioId}/roles/{rolId}`
  - `PUT /api/accesos/usuarios/{usuarioId}/estado`
- Fase D (galerias por usuario):
  - `GET /api/accesos/usuarios/{usuarioId}/galerias`
  - `PUT /api/accesos/usuarios/{usuarioId}/galerias`
  - `POST /api/accesos/usuarios/{usuarioId}/galerias/{empresaId}`
  - `DELETE /api/accesos/usuarios/{usuarioId}/galerias/{empresaId}`
- Auditoria base implementada:
  - tabla `AuditoriaSeguridad`
  - registro de mutaciones en roles, estados y galerias.
- Endpoint de consulta de auditoria implementado:
  - `GET /api/accesos/auditoria`

---

## 15) Priorizacion recomendada para continuar

1. Integridad referencial + idempotencia de SPs (Fase A).
2. Flags de SuperAdmin protegido + reglas backend (Fase B).
3. Matriz rol-permiso en `RolPermisos` y migracion gradual (Fase C).
4. Endpoints `/api/accesos/*` y UI `/accesos` (Fases D-E).
