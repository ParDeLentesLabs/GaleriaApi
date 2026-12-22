using Microsoft.Data.SqlClient;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Crea al vuelo las tablas de la migración 027 (renovaciones de contrato y memorándums emitidos),
/// aplica el ensanche de columnas de la 028, agrega las columnas del impuesto de arrendamiento de
/// la 031, el tipo de cambio del día de la 032, las ampliaciones de contrato con adenda de la 033 y el
/// histórico del factor del agua de la 035 y las sesiones, los avisos y el bloqueo de cuentas de la 036, la anulación de contratos de la 037 y el registro de
/// anulación de recibos de la 039 y las versiones de la plantilla y los contratos firmados de la 041. Las usan Renovar, Ampliar, el historial del cliente, el
/// memorándum, Impuestos, la deuda de agua y la Anulación de Recibos, así que cualquiera de ellos deja el esquema listo aunque
/// las migraciones todavía no se hayan corrido.
/// </summary>
internal static class EsquemaFase2
{
    private static volatile bool _listo;
    private static readonly SemaphoreSlim Candado = new(1, 1);

    private const string SqlTipoCambioDia = """
        CREATE TABLE dbo.TipoCambioDia (
            TipoCambioDiaId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_TipoCambioDia PRIMARY KEY,
            EmpresaId       int            NOT NULL,
            Fecha           date           NOT NULL,
            Valor           decimal(10,4)  NOT NULL CONSTRAINT CK_TipoCambioDia_Valor CHECK (Valor > 0),
            Vigente         bit            NOT NULL CONSTRAINT DF_TipoCambioDia_Vigente DEFAULT (1),
            Usuario         nvarchar(100)  NULL,
            Observacion     nvarchar(200)  NULL,
            FechaRegistro   datetime2(0)   NOT NULL CONSTRAINT DF_TipoCambioDia_Fecha DEFAULT (SYSDATETIME())
        );
        CREATE INDEX IX_TipoCambioDia_Empresa_Fecha ON dbo.TipoCambioDia (EmpresaId, Fecha, Vigente);
        """;

    // Migración 035: histórico del factor de los servicios medidos (S/ por m³ del agua). La hora es la de Lima,
    // como la muestra la pantalla (la API y el SQL Server corren en UTC).
    private const string SqlFactorServicio = """
        CREATE TABLE dbo.FactorServicio (
            FactorServicioId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_FactorServicio PRIMARY KEY,
            EmpresaId        int            NOT NULL,
            Servicio         nvarchar(10)   NOT NULL CONSTRAINT CK_FactorServicio_Servicio CHECK (Servicio IN (N'AGUA', N'LUZ')),
            Factor           decimal(18,4)  NOT NULL CONSTRAINT CK_FactorServicio_Factor CHECK (Factor > 0),
            Usuario          nvarchar(100)  NULL,
            FechaRegistro    datetime2(0)   NOT NULL
                CONSTRAINT DF_FactorServicio_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0)))
        );
        CREATE INDEX IX_FactorServicio_Empresa_Servicio ON dbo.FactorServicio (EmpresaId, Servicio, FactorServicioId DESC);
        """;

    // Migración 036: sesiones de trabajo en el servidor (S-11 y F-02) y avisos para los SuperAdmin (cuenta bloqueada).
    // Las horas son UTC.
    private const string SqlSesionUsuario = """
        CREATE TABLE dbo.SesionUsuario (
            SesionId           uniqueidentifier NOT NULL CONSTRAINT PK_SesionUsuario PRIMARY KEY,
            UsuarioId          int              NOT NULL,
            EmpresaId          int              NULL,
            InicioUtc          datetime2(0)     NOT NULL,
            UltimaActividadUtc datetime2(0)     NOT NULL,
            ExpiraEnUtc        datetime2(0)     NOT NULL,
            CerradaEnUtc       datetime2(0)     NULL,
            MotivoCierre       nvarchar(40)     NULL,
            Ip                 nvarchar(64)     NULL,
            Navegador          nvarchar(300)    NULL
        );
        CREATE INDEX IX_SesionUsuario_Usuario ON dbo.SesionUsuario (UsuarioId, CerradaEnUtc);
        CREATE INDEX IX_SesionUsuario_Vencimiento ON dbo.SesionUsuario (ExpiraEnUtc);
        """;

    private const string SqlAvisoSeguridad = """
        CREATE TABLE dbo.AvisoSeguridad (
            AvisoSeguridadId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_AvisoSeguridad PRIMARY KEY,
            Tipo             nvarchar(40)   NOT NULL,
            UsuarioId        int            NULL,
            Titulo           nvarchar(200)  NOT NULL,
            Detalle          nvarchar(1000) NULL,
            FechaUtc         datetime2(0)   NOT NULL CONSTRAINT DF_AvisoSeguridad_Fecha DEFAULT (SYSUTCDATETIME()),
            Atendido         bit            NOT NULL CONSTRAINT DF_AvisoSeguridad_Atendido DEFAULT (0),
            AtendidoPor      int            NULL,
            AtendidoUtc      datetime2(0)   NULL
        );
        CREATE INDEX IX_AvisoSeguridad_Pendientes ON dbo.AvisoSeguridad (Atendido, AvisoSeguridadId DESC);
        """;

    // Migración 037: anulación de contratos (N-01). Cada anulación deja quién, cuándo y por qué, y el detalle de lo que se
    // quitó. La hora es la de Lima, como la muestra la pantalla.
    private const string SqlContratoAnulacion = """
        CREATE TABLE dbo.ContratoAnulacion (
            ContratoAnulacionId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_ContratoAnulacion PRIMARY KEY,
            EmpresaId           int            NOT NULL,
            PadronId            int            NOT NULL,
            Reg                 int            NULL,
            Tienda              nvarchar(40)   NOT NULL,
            Inquilino           nvarchar(200)  NULL,
            SituacionAnterior   nvarchar(20)   NULL,
            FechaInicio         date           NULL,
            FechaFin            date           NULL,
            PagoMensual         decimal(18,2)  NULL,
            Moneda              nvarchar(20)   NULL,
            Motivo              nvarchar(400)  NOT NULL,
            CuotasQuitadas      int            NOT NULL,
            CargosQuitados      int            NOT NULL,
            TotalSoles          decimal(18,2)  NOT NULL,
            TotalDolares        decimal(18,2)  NOT NULL,
            Detalle             nvarchar(max)  NULL,
            Usuario             nvarchar(100)  NULL,
            FechaRegistro       datetime2(0)   NOT NULL
                CONSTRAINT DF_ContratoAnulacion_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0)))
        );
        CREATE INDEX IX_ContratoAnulacion_Padron ON dbo.ContratoAnulacion (EmpresaId, PadronId);
        CREATE INDEX IX_ContratoAnulacion_Tienda ON dbo.ContratoAnulacion (EmpresaId, Tienda);
        """;

    // Migración 039: anulación de recibos (cobros y egresos de caja). El recibo anulado solo quedaba con Estado = 0 y el día de la
    // anulación: ni quién, ni a qué hora, ni por qué. Cada anulación deja ahora su registro, con el detalle de las cuotas que se
    // reabrieron. La hora es la de Lima, como la muestra la pantalla.
    private const string SqlReciboAnulacion = """
        CREATE TABLE dbo.ReciboAnulacion (
            ReciboAnulacionId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_ReciboAnulacion PRIMARY KEY,
            EmpresaId         int            NOT NULL,
            MovimientoId      int            NOT NULL,
            Op                nvarchar(5)    NOT NULL,
            Recibo            nvarchar(30)   NOT NULL,
            Tienda            nvarchar(40)   NULL,
            Reg               int            NULL,
            Grupo             nvarchar(30)   NULL,
            Monto             decimal(18,2)  NOT NULL,
            Moneda            nvarchar(20)   NULL,
            CuotasReabiertas  int            NOT NULL,
            PagosAnulados     int            NOT NULL,
            Motivo            nvarchar(400)  NULL,
            Detalle           nvarchar(max)  NULL,
            Usuario           nvarchar(100)  NULL,
            UsuarioId         int            NULL,
            FechaRegistro     datetime2(3)   NOT NULL   -- hora de Lima, al milisegundo: varias anulaciones caben en un segundo y hay que saber cuál fue antes
                CONSTRAINT DF_ReciboAnulacion_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(3)))
        );
        CREATE INDEX IX_ReciboAnulacion_Movimiento ON dbo.ReciboAnulacion (EmpresaId, MovimientoId);
        CREATE INDEX IX_ReciboAnulacion_Tienda ON dbo.ReciboAnulacion (EmpresaId, Tienda, Reg);
        """;

    // Migración 045: cierre de caja por día (revisión funcional del 07/12/2026). Lo cierra la administración o, si nadie lo
    // hace, el cierre automático a las 00:00 de Lima; cada cambio posterior en un día cerrado queda en CajaReapertura.
    private const string SqlCajaCierre = """
        CREATE TABLE dbo.CajaCierre (
            EmpresaId      int            NOT NULL,
            Fecha          date           NOT NULL,
            Automatico     bit            NOT NULL,
            UsuarioId      int            NULL,
            Usuario        nvarchar(100)  NULL,
            IngresoSoles   decimal(18,2)  NOT NULL,
            SalidaSoles    decimal(18,2)  NOT NULL,
            IngresoDolares decimal(18,2)  NOT NULL,
            SalidaDolares  decimal(18,2)  NOT NULL,
            Recibos        int            NOT NULL,
            FechaRegistro  datetime2(0)   NOT NULL
                CONSTRAINT DF_CajaCierre_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0))),
            CONSTRAINT PK_CajaCierre PRIMARY KEY (EmpresaId, Fecha)
        );
        """;

    private const string SqlCajaReapertura = """
        CREATE TABLE dbo.CajaReapertura (
            CajaReaperturaId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_CajaReapertura PRIMARY KEY,
            EmpresaId        int            NOT NULL,
            Fecha            date           NOT NULL,
            Accion           nvarchar(20)   NOT NULL,
            Recibo           nvarchar(30)   NULL,
            Motivo           nvarchar(400)  NOT NULL,
            UsuarioId        int            NULL,
            Usuario          nvarchar(100)  NULL,
            FechaRegistro    datetime2(3)   NOT NULL
                CONSTRAINT DF_CajaReapertura_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(3)))
        );
        CREATE INDEX IX_CajaReapertura_Fecha ON dbo.CajaReapertura (EmpresaId, Fecha);
        """;

    // Migración 044: clave de cada pedido de cobro (M-01). Con la misma clave no se graba un segundo recibo.
    private const string SqlCobroClave = """
        CREATE TABLE dbo.CobroClave (
            EmpresaId     int           NOT NULL,
            Clave         nvarchar(64)  NOT NULL,
            MovimientoId  int           NOT NULL,
            Recibo        nvarchar(30)  NOT NULL,
            FechaRegistro datetime2(0)  NOT NULL CONSTRAINT DF_CobroClave_Fecha DEFAULT (SYSDATETIME()),
            CONSTRAINT PK_CobroClave PRIMARY KEY (EmpresaId, Clave)
        );
        """;

    // Migración 041: versiones de la plantilla del contrato. dbo.PlantillaContrato guardaba una sola por galería y cada cambio
    // pisaba al anterior: un contrato viejo, al volver a imprimirse, salía con las cláusulas de hoy. Cada guardado deja ahora su
    // versión (no se borra ni se edita) y cada contrato queda con la que regía cuando se registró.
    private const string SqlPlantillaContratoVersion = """
        CREATE TABLE dbo.PlantillaContratoVersion (
            PlantillaContratoVersionId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_PlantillaContratoVersion PRIMARY KEY,
            EmpresaId                  int            NOT NULL,
            Version                    int            NOT NULL,
            Clausulas                  nvarchar(max)  NOT NULL,   -- JSON: [{Numero, Cuerpo}], como dbo.PlantillaContrato
            Usuario                    nvarchar(150)  NULL,
            FechaRegistro              datetime2(0)   NOT NULL
                CONSTRAINT DF_PlantillaContratoVersion_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0)))
        );
        CREATE UNIQUE INDEX UX_PlantillaContratoVersion ON dbo.PlantillaContratoVersion (EmpresaId, Version);
        """;

    // Migración 041: la versión de la plantilla con que se imprime cada contrato. Se fija al registrarlo (alta o renovación);
    // los contratos de antes se fijan la primera vez que se imprimen, con la versión vigente en ese momento.
    private const string SqlContratoPlantilla = """
        CREATE TABLE dbo.ContratoPlantilla (
            EmpresaId                  int            NOT NULL,
            PadronId                   int            NOT NULL,
            PlantillaContratoVersionId int            NOT NULL
                CONSTRAINT FK_ContratoPlantilla_Version REFERENCES dbo.PlantillaContratoVersion (PlantillaContratoVersionId),
            Origen                     nvarchar(20)   NOT NULL,   -- ALTA | RENOVACION | PRIMERA_IMPRESION
            FechaRegistro              datetime2(0)   NOT NULL
                CONSTRAINT DF_ContratoPlantilla_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0))),
            CONSTRAINT PK_ContratoPlantilla PRIMARY KEY (EmpresaId, PadronId)
        );
        """;

    // Migración 041: el contrato firmado a mano y escaneado (o sus fotos), y las adendas firmadas. El archivo va al disco
    // (UploadSettings:BasePath/contratos/...); aquí quedan quién lo subió y cuándo. Quitarlo no lo borra: queda marcado con
    // quién, cuándo y por qué, y el archivo se conserva.
    private const string SqlContratoArchivo = """
        CREATE TABLE dbo.ContratoArchivo (
            ContratoArchivoId    int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_ContratoArchivo PRIMARY KEY,
            EmpresaId            int            NOT NULL,
            PadronId             int            NOT NULL,
            ContratoAmpliacionId int            NULL,         -- la adenda firmada; NULL = el contrato
            NombreOriginal       nvarchar(260)  NOT NULL,
            ContentType          nvarchar(100)  NOT NULL,
            TamanioBytes         bigint         NOT NULL,
            RutaRelativa         nvarchar(400)  NOT NULL,
            Observacion          nvarchar(200)  NULL,
            Usuario              nvarchar(100)  NULL,
            UsuarioId            int            NULL,
            FechaRegistro        datetime2(0)   NOT NULL
                CONSTRAINT DF_ContratoArchivo_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0))),
            Quitado              bit            NOT NULL CONSTRAINT DF_ContratoArchivo_Quitado DEFAULT (0),
            QuitadoPor           nvarchar(100)  NULL,
            QuitadoEl            datetime2(0)   NULL,
            MotivoQuitado        nvarchar(400)  NULL
        );
        CREATE INDEX IX_ContratoArchivo_Padron ON dbo.ContratoArchivo (EmpresaId, PadronId, Quitado);
        """;

    private const string SqlContratoRenovacion = """
        CREATE TABLE dbo.ContratoRenovacion (
            ContratoRenovacionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ContratoRenovacion PRIMARY KEY,
            EmpresaId        int            NOT NULL,
            PadronAnteriorId int            NOT NULL,
            RegAnterior      int            NULL,
            PadronNuevoId    int            NOT NULL,
            RegNuevo         int            NULL,
            Tienda           nvarchar(40)   NOT NULL,
            FechaInicio      date           NULL,
            FechaFin         date           NULL,
            NumeroMeses      int            NOT NULL,
            PagoMensual      decimal(18,2)  NOT NULL,
            Moneda           nvarchar(20)   NULL,
            Usuario          nvarchar(100)  NULL,
            FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_ContratoRenovacion_Fecha DEFAULT SYSUTCDATETIME()
        );
        """;

    // Migración 033: ampliaciones de plazo con adenda (el mismo contrato suma meses y se imprime la adenda).
    private const string SqlContratoAmpliacion = """
        CREATE TABLE dbo.ContratoAmpliacion (
            ContratoAmpliacionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ContratoAmpliacion PRIMARY KEY,
            EmpresaId        int            NOT NULL,
            PadronId         int            NOT NULL,
            Reg              int            NULL,
            Tienda           nvarchar(40)   NOT NULL,
            Numero           int            NOT NULL,
            FechaFinAnterior date           NOT NULL,
            FechaFinNueva    date           NOT NULL,
            MesesAnteriores  int            NOT NULL,
            MesesAgregados   int            NOT NULL,
            PagoMensual      decimal(18,2)  NOT NULL,
            Moneda           nvarchar(20)   NULL,
            Observacion      nvarchar(400)  NULL,
            Usuario          nvarchar(100)  NULL,
            FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_ContratoAmpliacion_Fecha DEFAULT SYSUTCDATETIME()
        );
        """;

    private const string SqlMemorandumEmision = """
        CREATE TABLE dbo.MemorandumEmision (
            MemorandumEmisionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MemorandumEmision PRIMARY KEY,
            EmpresaId        int            NOT NULL,
            Tipo             nvarchar(20)   NOT NULL,
            Anio             int            NOT NULL,
            Numero           nvarchar(30)   NOT NULL,
            Fecha            date           NOT NULL,
            Periodo          nvarchar(40)   NULL,
            Criterio         nvarchar(400)  NULL,
            Nota             nvarchar(1000) NULL,
            Cartas           int            NOT NULL,
            TotalSoles       decimal(18,2)  NOT NULL,
            TotalDolares     decimal(18,2)  NOT NULL,
            Contenido        nvarchar(max)  NOT NULL,
            Usuario          nvarchar(100)  NULL,
            FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_MemorandumEmision_Fecha DEFAULT SYSUTCDATETIME()
        );
        """;

    private const string SqlMemorandumCarta = """
        CREATE TABLE dbo.MemorandumCarta (
            MemorandumCartaId   int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MemorandumCarta PRIMARY KEY,
            MemorandumEmisionId int            NOT NULL
                CONSTRAINT FK_MemorandumCarta_Emision REFERENCES dbo.MemorandumEmision (MemorandumEmisionId),
            EmpresaId           int            NOT NULL,
            Clave               nvarchar(120)  NOT NULL,
            Nombre              nvarchar(200)  NULL,
            Tiendas             nvarchar(400)  NULL,
            Regs                nvarchar(400)  NULL,
            TotalSoles          decimal(18,2)  NOT NULL,
            TotalDolares        decimal(18,2)  NOT NULL
        );
        """;

    private static readonly string[] SqlAjustes =
    [
        """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ContratoRenovacion_Anterior'
                                                   AND object_id = OBJECT_ID('dbo.ContratoRenovacion'))
            CREATE INDEX IX_ContratoRenovacion_Anterior ON dbo.ContratoRenovacion (EmpresaId, PadronAnteriorId);
        """,
        """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ContratoRenovacion_Nuevo'
                                                   AND object_id = OBJECT_ID('dbo.ContratoRenovacion'))
            CREATE INDEX IX_ContratoRenovacion_Nuevo ON dbo.ContratoRenovacion (EmpresaId, PadronNuevoId);
        """,
        """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ContratoAmpliacion_Padron'
                                                   AND object_id = OBJECT_ID('dbo.ContratoAmpliacion'))
            CREATE INDEX IX_ContratoAmpliacion_Padron ON dbo.ContratoAmpliacion (EmpresaId, PadronId);
        """,
        """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MemorandumEmision_Numero'
                                                   AND object_id = OBJECT_ID('dbo.MemorandumEmision'))
            CREATE INDEX IX_MemorandumEmision_Numero ON dbo.MemorandumEmision (EmpresaId, Tipo, Anio, Numero);
        """,
        """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MemorandumCarta_Clave'
                                                   AND object_id = OBJECT_ID('dbo.MemorandumCarta'))
            CREATE INDEX IX_MemorandumCarta_Clave ON dbo.MemorandumCarta (EmpresaId, Clave);
        """,
        // Migración 028: el documento del inquilino puede ser un carné de extranjería o uno de
        // los documentos cortos de FoxPro; estas dos columnas se quedaron cortas y truncaban.
        """
        IF EXISTS (SELECT 1 FROM sys.columns
                   WHERE object_id = OBJECT_ID('dbo.CtaCte') AND name = 'DNI' AND max_length < 30)
            ALTER TABLE dbo.CtaCte ALTER COLUMN DNI nvarchar(15) NULL;
        """,
        """
        IF EXISTS (SELECT 1 FROM sys.columns
                   WHERE object_id = OBJECT_ID('dbo.Movimiento') AND name = 'DNI' AND max_length < 30)
            ALTER TABLE dbo.Movimiento ALTER COLUMN DNI nvarchar(15) NULL;
        """,
        // Migración 031: el impuesto de arrendamiento como FoxPro. El período guarda su
        // vencimiento, su tipo de cambio y la fecha de emisión (periodo.DBF, iconsta.tc,
        // arren.fecha_emi); cada fila, el contrato declarado (moneda, monto, TC, %, RUC o DNI)
        // y el pago a SUNAT (Nº de orden, fecha, interés e importe pagado de cuadro2.scx).
        ColumnaNueva("PeriodosImpuesto", "FechaVencimiento", "date NULL"),
        ColumnaNueva("PeriodosImpuesto", "TipoCambio", "decimal(10,3) NULL"),
        ColumnaNueva("PeriodosImpuesto", "FechaEmision", "date NULL"),
        ColumnaNueva("Arrendamiento", "Reg", "int NULL"),
        ColumnaNueva("Arrendamiento", "Documento", "nvarchar(15) NOT NULL CONSTRAINT DF_Arrendamiento_Documento DEFAULT (N'')"),
        ColumnaNueva("Arrendamiento", "Metraje", "decimal(10,2) NULL"),
        ColumnaNueva("Arrendamiento", "Upe", "nvarchar(30) NOT NULL CONSTRAINT DF_Arrendamiento_Upe DEFAULT (N'')"),
        ColumnaNueva("Arrendamiento", "Moneda", "nvarchar(10) NOT NULL CONSTRAINT DF_Arrendamiento_Moneda DEFAULT (N'SOLES')"),
        ColumnaNueva("Arrendamiento", "Monto", "decimal(12,2) NOT NULL CONSTRAINT DF_Arrendamiento_Monto DEFAULT (0)"),
        ColumnaNueva("Arrendamiento", "TipoCambio", "decimal(10,3) NOT NULL CONSTRAINT DF_Arrendamiento_TipoCambio DEFAULT (0)"),
        ColumnaNueva("Arrendamiento", "Porcentaje", "decimal(5,2) NOT NULL CONSTRAINT DF_Arrendamiento_Porcentaje DEFAULT (0)"),
        ColumnaNueva("Arrendamiento", "NumeroOrden", "nvarchar(15) NOT NULL CONSTRAINT DF_Arrendamiento_NumeroOrden DEFAULT (N'')"),
        ColumnaNueva("Arrendamiento", "FechaPago", "date NULL"),
        ColumnaNueva("Arrendamiento", "Interes", "decimal(12,2) NOT NULL CONSTRAINT DF_Arrendamiento_Interes DEFAULT (0)"),
        ColumnaNueva("Arrendamiento", "ImportePagado", "decimal(12,2) NOT NULL CONSTRAINT DF_Arrendamiento_ImportePagado DEFAULT (0)"),
        ColumnaNueva("Arrendamiento", "Orden", "int NULL"),
        // Migración 032: el cobro en dólares se queda con el id del tipo de cambio del día que
        // usó, para poder rehacer la conversión mucho después aunque ese valor se haya corregido.
        ColumnaNueva("Movimiento", "TipoCambioDiaId", "int NULL"),
        // Migración 033: la descarga de una adenda se registra aparte de la del contrato.
        """
        IF EXISTS (SELECT 1 FROM sys.check_constraints
                   WHERE name = 'CK_ContratoDescarga_Tipo' AND parent_object_id = OBJECT_ID('dbo.ContratoDescarga')
                     AND definition NOT LIKE '%ADENDA[_]PDF%')
        BEGIN
            ALTER TABLE dbo.ContratoDescarga DROP CONSTRAINT CK_ContratoDescarga_Tipo;
            ALTER TABLE dbo.ContratoDescarga ADD CONSTRAINT CK_ContratoDescarga_Tipo
                CHECK (TipoArchivo IN ('WORD', 'PDF', 'ADENDA_DOC', 'ADENDA_PDF'));
        END
        """,
        // Migración 034: un número de adenda por contrato. La numeración va bajo el candado de la tienda; el índice
        // lo asegura ante cualquier otro camino. Solo se crea si no quedaron números repetidos.
        """
        IF OBJECT_ID('dbo.ContratoAmpliacion', 'U') IS NOT NULL
           AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_ContratoAmpliacion_Numero'
                                                     AND object_id = OBJECT_ID('dbo.ContratoAmpliacion'))
           AND NOT EXISTS (SELECT 1 FROM dbo.ContratoAmpliacion GROUP BY EmpresaId, PadronId, Numero HAVING COUNT(*) > 1)
            CREATE UNIQUE INDEX UX_ContratoAmpliacion_Numero ON dbo.ContratoAmpliacion (EmpresaId, PadronId, Numero);
        """,
        // Migración 036: bloqueo por intentos fallidos. IntentosFallidos y BloqueadoHasta ya existían sin usar; se suman las
        // rondas de 5 fallos que lleva la cuenta, el bloqueo total, cuándo ocurrió y el último fallo (para no acumular
        // fallos de hace meses).
        ColumnaNueva("Usuario", "BloqueosSeguidos", "int NOT NULL CONSTRAINT DF_Usuario_BloqueosSeguidos DEFAULT (0)"),
        ColumnaNueva("Usuario", "CuentaBloqueada", "bit NOT NULL CONSTRAINT DF_Usuario_CuentaBloqueada DEFAULT (0)"),
        ColumnaNueva("Usuario", "CuentaBloqueadaEn", "datetime2 NULL"),
        ColumnaNueva("Usuario", "UltimoFalloIngreso", "datetimeoffset NULL"),
        // Migración 042: quién guardó cada versión de la plantilla y desde dónde (la administración de la galería también la
        // edita): usuario, rol, IP con que llegó el pedido, navegador y el equipo (nombre que se le puso en ese navegador y su
        // identificador). Las versiones de antes quedan sin estos datos.
        ColumnaNueva("PlantillaContratoVersion", "UsuarioId", "int NULL"),
        ColumnaNueva("PlantillaContratoVersion", "Rol", "nvarchar(40) NULL"),
        ColumnaNueva("PlantillaContratoVersion", "Ip", "nvarchar(64) NULL"),
        ColumnaNueva("PlantillaContratoVersion", "Navegador", "nvarchar(400) NULL"),
        ColumnaNueva("PlantillaContratoVersion", "EquipoNombre", "nvarchar(60) NULL"),
        ColumnaNueva("PlantillaContratoVersion", "EquipoId", "nvarchar(40) NULL"),
        // Migración 041: la plantilla que ya tenía guardada cada galería pasa a ser su versión 1 (con su fecha y su autor).
        """
        IF OBJECT_ID('dbo.PlantillaContrato', 'U') IS NOT NULL AND OBJECT_ID('dbo.PlantillaContratoVersion', 'U') IS NOT NULL
            INSERT INTO dbo.PlantillaContratoVersion (EmpresaId, Version, Clausulas, Usuario, FechaRegistro)
            SELECT p.EmpresaId, 1, p.Clausulas, p.ModificadoPor,
                   CAST(SWITCHOFFSET(TODATETIMEOFFSET(p.FechaModificacion, '+00:00'), '-05:00') AS datetime2(0))
            FROM dbo.PlantillaContrato p
            WHERE NOT EXISTS (SELECT 1 FROM dbo.PlantillaContratoVersion v WHERE v.EmpresaId = p.EmpresaId);
        """,
        // Migración 043: el orden de las galerías en las listas (elegir galería, Accesos, cambiar de galería). Lo fija el
        // SuperAdmin arrastrándolas en Accesos → Galerías. La galería que no tiene orden (las de siempre la primera vez, o
        // una creada después en la base) se pone al final, en el orden por nombre en que salían hasta ahora.
        ColumnaNueva("Empresa", "Orden", "int NULL"),
        """
        IF COL_LENGTH('dbo.Empresa', 'Orden') IS NOT NULL
            EXEC sp_executesql N'
                WITH sin_orden AS (
                    SELECT EmpresaId,
                           ROW_NUMBER() OVER (ORDER BY Activo DESC, NombreComercial, RazonSocial, EmpresaId) AS n
                    FROM dbo.Empresa
                    WHERE Orden IS NULL)
                UPDATE e
                   SET Orden = (SELECT ISNULL(MAX(Orden), 0) FROM dbo.Empresa) + s.n
                  FROM dbo.Empresa e
                  JOIN sin_orden s ON s.EmpresaId = e.EmpresaId;';
        """,
        // Migración 046 (S-32): versión de cada ficha que se edita en pantalla. SQL Server la cambia sola en cada UPDATE; al
        // guardar, si ya no es la que se leyó, otra persona la cambió y no se pisa (409 FICHA_CAMBIADA).
        ColumnaNueva("Padron", "RowVersion", "rowversion"),
        ColumnaNueva("Inquilino", "RowVersion", "rowversion"),
        ColumnaNueva("Tienda", "RowVersion", "rowversion"),
        ColumnaNueva("Piso", "RowVersion", "rowversion"),
        // Migración 047 (S-30): el rol es de la persona en UNA galería. NULL = vale en todas sus galerías (así quedaron los
        // roles de antes y el de SuperAdmin); con galería, solo en esa. El token toma los roles de la galería elegida.
        ColumnaNueva("UsuarioRoles", "EmpresaId", "int NULL"),
        """
        IF COL_LENGTH('dbo.UsuarioRoles', 'EmpresaId') IS NOT NULL
           AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_UsuarioRoles_Usuario_Empresa' AND object_id = OBJECT_ID('dbo.UsuarioRoles'))
            EXEC sp_executesql N'CREATE INDEX IX_UsuarioRoles_Usuario_Empresa ON dbo.UsuarioRoles (UsuarioId, EmpresaId) INCLUDE (RolId);';
        """,
        // Migración 048 (P-03): la nota del recibo de cobro (FoxPro la imprimía; la web la perdía) y lo que el contrato quedó
        // debiendo en ese concepto después del cobro (FoxPro: CANCELADO si saldo − monto ≤ 0). Los recibos de antes quedan NULL.
        ColumnaNueva("Movimiento", "Nota", "nvarchar(300) NULL"),
        ColumnaNueva("Movimiento", "SaldoQueda", "decimal(18,2) NULL"),
    ];

    /// <summary>
    /// Agrega una columna si la tabla existe y aún no la tiene. Va en su propio lote: SQL Server
    /// compila el lote entero y fallaría si otra sentencia la usara en el mismo.
    /// </summary>
    private static string ColumnaNueva(string tabla, string columna, string definicion) =>
        $"""
        IF OBJECT_ID('dbo.{tabla}', 'U') IS NOT NULL AND COL_LENGTH('dbo.{tabla}', '{columna}') IS NULL
            ALTER TABLE dbo.{tabla} ADD {columna} {definicion};
        """;

    /// <summary>Deja el esquema listo. Va fuera de cualquier transacción.</summary>
    public static async Task AsegurarAsync(SqlConnection conn, CancellationToken ct)
    {
        if (_listo) return;

        await Candado.WaitAsync(ct);
        try
        {
            if (_listo) return;

            // Cada tabla en su propio lote: SQL Server compila el lote entero y la hija fallaría
            // al ver una referencia a la tabla madre que todavía no existe.
            if (!await ExisteTablaAsync(conn, "dbo.ContratoRenovacion", ct))
                await EjecutarAsync(conn, SqlContratoRenovacion, ct);
            if (!await ExisteTablaAsync(conn, "dbo.ContratoAmpliacion", ct))
                await EjecutarAsync(conn, SqlContratoAmpliacion, ct);
            if (!await ExisteTablaAsync(conn, "dbo.MemorandumEmision", ct))
                await EjecutarAsync(conn, SqlMemorandumEmision, ct);
            if (!await ExisteTablaAsync(conn, "dbo.MemorandumCarta", ct))
                await EjecutarAsync(conn, SqlMemorandumCarta, ct);
            if (!await ExisteTablaAsync(conn, "dbo.TipoCambioDia", ct))
                await EjecutarAsync(conn, SqlTipoCambioDia, ct);
            if (!await ExisteTablaAsync(conn, "dbo.FactorServicio", ct))
                await EjecutarAsync(conn, SqlFactorServicio, ct);
            if (!await ExisteTablaAsync(conn, "dbo.SesionUsuario", ct))
                await EjecutarAsync(conn, SqlSesionUsuario, ct);
            if (!await ExisteTablaAsync(conn, "dbo.AvisoSeguridad", ct))
                await EjecutarAsync(conn, SqlAvisoSeguridad, ct);
            if (!await ExisteTablaAsync(conn, "dbo.ContratoAnulacion", ct))
                await EjecutarAsync(conn, SqlContratoAnulacion, ct);
            if (!await ExisteTablaAsync(conn, "dbo.ReciboAnulacion", ct))
                await EjecutarAsync(conn, SqlReciboAnulacion, ct);
            if (!await ExisteTablaAsync(conn, "dbo.PlantillaContratoVersion", ct))
                await EjecutarAsync(conn, SqlPlantillaContratoVersion, ct);
            if (!await ExisteTablaAsync(conn, "dbo.ContratoPlantilla", ct))
                await EjecutarAsync(conn, SqlContratoPlantilla, ct);
            if (!await ExisteTablaAsync(conn, "dbo.ContratoArchivo", ct))
                await EjecutarAsync(conn, SqlContratoArchivo, ct);
            if (!await ExisteTablaAsync(conn, "dbo.CobroClave", ct))
                await EjecutarAsync(conn, SqlCobroClave, ct);
            if (!await ExisteTablaAsync(conn, "dbo.CajaCierre", ct))
                await EjecutarAsync(conn, SqlCajaCierre, ct);
            if (!await ExisteTablaAsync(conn, "dbo.CajaReapertura", ct))
                await EjecutarAsync(conn, SqlCajaReapertura, ct);

            foreach (var sql in SqlAjustes)
                await EjecutarAsync(conn, sql, ct);

            _listo = true;
        }
        finally
        {
            Candado.Release();
        }
    }

    private static async Task<bool> ExisteTablaAsync(SqlConnection conn, string tabla, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(
            "SELECT CASE WHEN OBJECT_ID(@Tabla, 'U') IS NULL THEN 0 ELSE 1 END;", conn);
        cmd.Parameters.AddWithValue("@Tabla", tabla);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    private static async Task EjecutarAsync(SqlConnection conn, string sql, CancellationToken ct)
    {
        try
        {
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 60 };
            await cmd.ExecuteNonQueryAsync(ct);
        }
        // 2714: el objeto ya existe; 1913: el índice ya existe; 2705: la columna ya existe. Pasa si
        // dos instancias de la API crean el esquema a la vez, y no es un error. 3728: la otra instancia
        // ya quitó la restricción que se iba a reemplazar.
        catch (SqlException ex) when (ex.Number is 2714 or 1913 or 2705 or 3728)
        {
        }
    }
}
