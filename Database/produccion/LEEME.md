# Base de producción: arranque desde cero

Producción empieza vacía de operación (decisión del 14/11/2026): **sin tiendas ni inquilinos**,
sin contratos, cuotas, cobros ni recibos. Se conserva la configuración: la galería y la
configuración del recibo, los pisos, los tipos de sótano, el catálogo de conceptos, las constantes
(también las de impuestos), las series de recibo, los factores de arbitrios y de agua, el tipo de
cambio de SUNAT, los módulos, los roles y los permisos.

El procedimiento completo del pase (servidor, dominio, secretos, respaldos) está en el repo
GaleriaInfra: `Infra/produccion/LEEME.md`. El paso «arranque» de `Infra/produccion/pase.sh` corre
este script con los parámetros de `produccion.conf`. Esto es lo que hace por dentro.

## Pasos

1. **Restaurar el último respaldo de `GaleriaQA`** como `GaleriaProd` en el mismo SQL Server de QA
   (está en `/data/galeria/qa/backups/`; `pase.sh base` lo hace con `WITH MOVE`).
   - La API aplica sola, al arrancar, las migraciones que falten (`EsquemaFase2`), también con el
     login propio de producción (probado el 14/11/2026: es `db_owner` de su base y nada más).
2. **Correr `arranque_desde_cero.sql`** sobre `GaleriaProd`:
   - revisar los parámetros marcados con `-- @param`:
     - `@SuperAdmin`: el SuperAdmin protegido;
     - `@OtrosSuperAdmin`: los demás SuperAdmin, por rol; como mucho 3 en total;
     - `@AdminsGaleria`: los usuarios con rol AdminGaleria;
     - además `@GaleriasActivas`, `@DireccionGaleria`, `@TelefonoGaleria` e `@InvalidarClavesAdmins`;
   - primero con `@Aplicar = 0`: muestra lo que borraría y lo deshace;
   - si está bien, con `@Aplicar = 1`.

   No corre sobre `GaleriaDev` ni `GaleriaQA`. Se puede repetir sin problema: la segunda vez solo
   vuelve a invalidar las claves de prueba y a limpiar bloqueos.
3. **Levantar la API** con `deploy-prod.yml` (unir el PR a `master`). Nada de secretos en el
   repositorio: todo va en el Environment `PROD` de GitHub, y `SUPERADMINS_PERMITIDOS_PROD` lleva
   los mismos correos que `@SuperAdmin` y `@OtrosSuperAdmin`.
4. **Entrar con un SuperAdmin** y, en Accesos → Usuarios, generar una **clave temporal** a cada
   AdminGaleria: su clave de prueba quedó invalidada.
5. **Revisar la configuración**:
   - Accesos → Galerías: dirección y teléfono reales de la galería (la dirección sale en los contratos).
   - Configuración de la galería (datos del recibo).
   - Impuestos → Constantes: renta 5 % e IGV 0 % (persona natural, como FoxPro).
   - Mantenimiento → Tipo de Cambio: sincronizar con SUNAT y cargar el del día.
6. **Cargar la operación**: tiendas (Padrón de Tiendas), inquilinos y después los contratos vigentes.

## Ensayo del 14/11/2026 (copia del respaldo de QA del día, en Galeria123)

- Ensayo, aplicación y una segunda aplicación sin errores. El trigger del SuperAdmin queda encendido.
- Quedan 0 tiendas, 0 inquilinos, 0 contratos y 0 movimientos. Siguen 22 pisos, 19 conceptos y
  1 galería activa (Exportadores). Salen 254 tiendas, con sus 6 propietarios y 4 documentos, y
  346 inquilinos.
- Usuarios activos:
  - `pardelentes@gmail.com`: SuperAdmin, protegido;
  - `ollaraya@gmail.com`: SuperAdmin por rol;
  - `andrea12cp@gmail.com`, `alfre1475@gmail.com` y `cleison5868@gmail.com`: AdminGaleria.

  Todos tienen la galería 3. La API cuenta 2 SuperAdmin. `juan@ejemplo.com` pasa a Eliminado.
- Antes, con el mismo respaldo: la API en modo `Production` con un login que solo es `db_owner` de su
  base (+ `VIEW SERVER STATE`) arranca y vuelve a crear una columna quitada a propósito. 87 GET × 2
  roles dieron 0 errores 500.

## Qué conviene saber

- Las series de recibo quedan en 0: los recibos empiezan en `CO-00001`, `CM-00001` y `EC-00001` /
  `EC1-00001`. FoxPro usaba las series `A-`, `M-`, `AE-` y `ME-`, así que no se cruzan.
- El Nº de registro de los contratos (Reg) sigue la secuencia `PadronRegSeq`, que no se reinicia
  (FoxPro llegó hasta el 28845).
- Los memorándums vuelven a numerarse desde `001` en el año.
- La protección de SuperAdmin pasa del usuario de pruebas a `@SuperAdmin`. Para eso el script apaga
  `TR_Usuario_ProtectSuperAdmin` y lo vuelve a encender dentro de la misma transacción. Solo un
  usuario puede tener la marca `IsSuperAdmin` (`UX_Usuario_ActiveSuperAdmin_Unique`); los otros
  SuperAdmin lo son por rol, y la API acepta la marca o el rol.
- Las fotos de las galerías y los documentos adjuntos no viajan con la base (están en la carpeta de
  archivos de QA): producción empieza con la foto genérica y sin adjuntos.
