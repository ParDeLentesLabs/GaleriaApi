# Base de producción: arranque desde cero

Producción empieza sin historia: sin contratos, cuotas, cobros ni recibos. Se conservan las
**tiendas** y los **inquilinos** reales (las cargas de FoxPro), los pisos, el catálogo de
conceptos, las constantes, los módulos y los roles.

## Pasos

1. **Restaurar una copia de `GaleriaDev`** como base nueva (por ejemplo `GaleriaProd`) en el
   SQL Server de producción, con volumen persistente y respaldo programado.
   - `GaleriaDev` ya tiene todas las migraciones (hasta la 030).
   - Si se parte de `GaleriaQA`, correr antes `026`, `029` y `030` de `Database/migrations`.
     La `027`, la `028` y la `031` las aplica la API sola al arrancar.
2. **Correr `arranque_desde_cero.sql`** sobre la base nueva:
   - revisar `@SuperAdmin` (el administrador que entra a Accesos) y `@Oficiales`;
   - primero con `@Aplicar = 0`: muestra lo que borraría y lo deshace;
   - si está bien, con `@Aplicar = 1`.

   No corre sobre `GaleriaDev` ni `GaleriaQA`. Se puede repetir sin problema.
3. **Levantar la API** apuntando a la base nueva, con las variables de entorno de siempre
   (`ConnectionStrings__DefaultConnection`, `JwtSettings__*`, `Cors__AllowedOrigins__*`). Nada
   de secretos en el repositorio.
4. **Entrar con el administrador** y, en Accesos → Usuarios, generar una **clave temporal** a
   cada usuario oficial: la que tienen ahora es la de prueba, compartida.
5. **Revisar la configuración**:
   - Impuestos → Constantes: renta 5 % e IGV 0 % (persona natural, como FoxPro).
   - Mantenimiento → Tipo de Cambio: sincronizar con SUNAT.
6. **Registrar los contratos vigentes** en Padrón de Tiendas: las tiendas y los inquilinos ya
   están cargados.

## Qué conviene saber

- Los recibos empiezan en `CO-00001`, `CM-00001` y `EC-00001` / `EC1-00001`. FoxPro usaba las
  series `A-`, `M-`, `AE-` y `ME-`, así que no se cruzan.
- El Nº de registro de los contratos (Reg) sigue la secuencia `PadronRegSeq`, que no se
  reinicia (FoxPro llegó hasta el 28845).
- Los memorándums vuelven a numerarse desde `001` en el año.
- El script también da de baja a los usuarios de prueba y traspasa la protección de
  superadministrador al usuario de `@SuperAdmin` (apaga y vuelve a encender
  `TR_Usuario_ProtectSuperAdmin` dentro de la misma transacción).
