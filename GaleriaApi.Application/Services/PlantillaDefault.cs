using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Application.Services;

/// <summary>
/// Cláusulas estándar del contrato de arrendamiento.
/// Los placeholders {{...}} se sustituyen en tiempo de generación.
/// </summary>
public static class PlantillaDefault
{
    /// <summary>
    /// Adenda de ampliación de plazo: el mismo contrato suma meses. Los marcadores ADENDA_* los llena
    /// ContratoHelper.Resolver con la ampliación registrada; el monto es el pago mensual acordado para los meses nuevos.
    /// </summary>
    public static List<ClausulaContrato> ClausulasAdenda() =>
    [
        new()
        {
            Numero = "PRIMERO",
            Cuerpo = "Las partes celebraron un Contrato de Arrendamiento sobre el Local Comercial ubicado en {{ARRENDADOR_DIRECCION}} Tienda {{TIENDA_PUESTO}} (U.P.E {{TIENDA_UPE}}) {{TIENDA_PISO}}, con un área de {{TIENDA_AREA}} M2, cuyo plazo vence el {{ADENDA_FIN_ANTERIOR}}."
        },
        new()
        {
            Numero = "SEGUNDO",
            Cuerpo = "Por la presente Adenda las partes acuerdan ampliar el plazo del Contrato en {{ADENDA_MESES_NUM}} ({{ADENDA_MESES_TEXTO}}) MESES, forzosos y obligatorios para ambas partes, contados desde el {{ADENDA_FIN_ANTERIOR}}, de modo que el Contrato vencerá indefectiblemente el {{ADENDA_FIN_NUEVO}}. Con esta ampliación el plazo total del Contrato es de {{ADENDA_PLAZO_TOTAL_NUM}} ({{ADENDA_PLAZO_TOTAL_TEXTO}}) MESES."
        },
        new()
        {
            Numero = "TERCERO",
            Cuerpo = "Durante el plazo ampliado el monto del Arrendamiento mensual es de {{MONEDA_SIMBOLO}} {{MONTO_NUM}} ({{MONTO_TEXTO}} {{MONEDA_NOMBRE}}), los cuales serán pagados de forma adelantada sin requerimiento alguno por EL ARRENDADOR."
        },
        new()
        {
            Numero = "CUARTO",
            Cuerpo = "Todas las demás cláusulas del Contrato de Arrendamiento que no se opongan a la presente Adenda se mantienen vigentes y sin modificación. La presente Adenda forma parte integrante del Contrato."
        },
        new()
        {
            Numero = "QUINTO",
            Cuerpo = "Las partes declaran que en la celebración de la presente Adenda no ha mediado dolo, error, violencia e intimidación, ni cualquier otro hecho que pudiera ser considerado como causal de nulidad y/o anulabilidad, por lo que se ratifican en cada uno de sus términos. La presente Adenda se suscribe en la ciudad de Lima, Distrito de La Victoria, el {{ADENDA_FECHA}}, en dos ejemplares de igual valor y contenido para ambas partes."
        },
    ];

    public static List<ClausulaContrato> Clausulas() =>
    [
        new()
        {
            Numero = "PRIMERO",
            Cuerpo = "EL ARRENDADOR da en arrendamiento a favor de EL ARRENDATARIO, el Local Comercial ubicado en {{ARRENDADOR_DIRECCION}} Tienda {{TIENDA_PUESTO}} (U.P.E {{TIENDA_UPE}}) {{TIENDA_PISO}}, con un área de {{TIENDA_AREA}} M2, obligándose este último a usarlo en el plazo y en las condiciones que serán detalladas en las siguientes cláusulas."
        },
        new()
        {
            Numero = "SEGUNDO",
            Cuerpo = "El Plazo del presente Contrato es de {{PLAZO_MESES_NUM}} ({{PLAZO_MESES_TEXTO}}) MESES forzoso y obligatorio para ambas partes, que empezará a regir desde el {{FECHA_INICIO_DIA}} de {{FECHA_INICIO_MES}} del {{FECHA_INICIO_ANNO}}, fecha en que se vencerá indefectiblemente el {{FECHA_FIN_DIA}} de {{FECHA_FIN_MES}} del {{FECHA_FIN_ANNO}}."
        },
        new()
        {
            Numero = "TERCERO",
            Cuerpo = "El monto del Arrendamiento mensual es de {{MONEDA_SIMBOLO}} {{MONTO_NUM}} ({{MONTO_TEXTO}} {{MONEDA_NOMBRE}}) los cuales serán pagados de forma adelantada sin requerimiento alguno por EL ARRENDADOR."
        },
        new()
        {
            Numero = "CUARTO",
            Cuerpo = "De conformidad al art. 5° de la ley N° 30201 que modifica el art. 594° del Código Procesal Civil, las partes declaran que EL ARRENDATARIO se allana desde ya a la demanda judicial para desocupar el inmueble por las causales de vencimiento de contrato de arrendamiento o por incumplimiento del pago de la renta de 2 meses y quince días, acuerdo a lo establecido en el art. 330° y siguientes del Código Procesal Civil. Paralelamente EL ARRENDADOR podrá demandar por vía Ejecutiva la cancelación de los arrendamientos mensuales impagos y de los que se devenguen durante el transcurso de la Acción, como los intereses bancarios y penales que correspondan."
        },
        new()
        {
            Numero = "QUINTO",
            Cuerpo = "El local Alquilado, sólo podrá ser usado para el actual giro comercial, quedando bajo responsabilidad del ARRENDATARIO. Queda expresamente prohibido el uso del Local comercial como vivienda, centro de concentración Política, reuniones sociales, asambleas, cualquiera fuera su objetivo, la preparación en el local alquilado de cualquier tipo de comidas. Queda terminantemente prohibido el uso en el local alquilado de cocinas, velas, lámparas a kerosene, petróleo o gas, y en general el uso de cualquier artículo inflamable o que deteriore el acabado del Local. La infracción de ésta obligación será causal de Disolución del presente contrato, de conformidad con el inciso tercero del Art. 1697 del Código Civil."
        },
        new()
        {
            Numero = "SEXTO",
            Cuerpo = "EL ARRENDATARIO declara haber recibido el bien alquilado en buen estado, muros, techos, pisos, puerta y cerrajería completa, así como también el suministro Eléctrico, en buenas condiciones de uso y funcionamiento; obligándose expresamente a mantener el local que se le arrienda en las mismas condiciones recibidas y a reparar por su cuenta cualquier daño o desperfecto que se origine en el local Arrendado, cualquiera fuera la causa que la produzca."
        },
        new()
        {
            Numero = "SEPTIMO",
            Cuerpo = "Queda convenido entre las partes que EL ARRENDADOR podrá realizar inspecciones en el bien materia del presente contrato cuando lo estime conveniente para verificar el buen uso del local, de sus instalaciones y para constatar el cumplimiento por parte del ARRENDATARIO de las obligaciones inherentes a este contrato, para sancionar con la resolución del mismo en caso de que las infracciones cometidas lo ameriten de acuerdo a Ley."
        },
        new()
        {
            Numero = "OCTAVO",
            Cuerpo = "EL ARRENDATARIO no podrá ejecutar ninguna obra que implique la modificación o alteración de las características actuales del bien que afecten la estructura, la fachada y acabado del Local. La única mejora que pueda realizarse en el local es la pintura de paredes, de puertas, techos, la cual debe conservar el color original y quedará en beneficio de EL ARRENDADOR."
        },
        new()
        {
            Numero = "NOVENO",
            Cuerpo = "Queda expresamente PROHIBIDO a EL ARRENDATARIO Sub-Arrendar total o parcialmente el Local y la Cesión o traspaso del contrato sin consentimiento escrito de EL ARRENDADOR; en caso contrario éste podrá disolver el presente contrato como señala en el Inciso Cuarto del Art. 1697 del Código Civil."
        },
        new()
        {
            Numero = "DECIMO",
            Cuerpo = "Los Gastos que se generan en el local comercial materia del presente contrato y los correspondientes a los servicios públicos tales como consumo de energía eléctrica, teléfono, I.G.V., arbitrios municipales, y demás contribuciones creadas o por crearse, serán de cargo de EL ARRENDATARIO, con la única excepción de que por Ley el Impuesto Predial es de cargo de EL ARRENDADOR."
        },
        new()
        {
            Numero = "DECIMO PRIMERO",
            Cuerpo = "Ambas partes declaran conocer que los pagos respecto al Régimen Tributario de Limpieza Pública, Serenazgo, Parques y Jardines, correspondientes a la Jurisdicción del Distrito de La Victoria, corren a cuenta de EL ARRENDATARIO, comprometiéndose éste, oportuna y expresamente a cancelar los recibos girados por la Municipalidad. En caso que EL ARRENDATARIO no cumpliera con efectuar los pagos por dicho concepto, EL ARRENDADOR está autorizado a comunicar a la Municipalidad para que efectúe el cobro indicado."
        },
        new()
        {
            Numero = "DECIMO SEGUNDO",
            Cuerpo = "Queda convenido entre las partes que será de cuenta de EL ARRENDATARIO el pago mensual por concepto de gastos de Administración y mantenimiento en general, cantidad que será reajustada de acuerdo con las variaciones en los cobros de servicios de agua, electricidad y mantenimiento en general sobre la base a la liquidación correspondiente. De igual modo, queda convenido que el pago de mantenimiento será cancelado puntualmente el último día de cada mes; su retraso generará un interés diario equivalente al interés bancario vigente a la fecha del incumplimiento de la obligación."
        },
        new()
        {
            Numero = "DECIMO TERCERO",
            Cuerpo = "EL ARRENDADOR queda liberado de toda responsabilidad por deficiencia, paralización o trastorno de cualquier naturaleza en los servicios antes mencionados, los que son de responsabilidad de las Empresas Públicas que proporcionan dichos servicios. Queda convenido entre las partes que EL ARRENDADOR no asume responsabilidad alguna por los daños, siniestros y/o robos que se ocasionen en el local por negligencia, caso fortuito o fuerza mayor, no teniendo EL ARRENDATARIO derecho a reclamo, debiendo tomar por su cuenta y riesgo los seguros y/o previsiones necesarios."
        },
        new()
        {
            Numero = "DECIMO CUARTO",
            Cuerpo = "Al vencimiento del presente contrato EL ARRENDATARIO se compromete expresamente a restituir el local en las mismas condiciones en que le fue entregado con la presentación de los recibos o facturas de abono de la renta y los de pago de servicios a su cargo que se hayan devengado hasta que EL ARRENDADOR tome posesión del Local Comercial alquilado. EL ARRENDADOR tiene derecho en mérito al Art. 1704 del Código Civil a exigir al término del presente contrato la devolución del local alquilado, y a cobrar la suma de {{MONEDA_SIMBOLO}} {{MONTO_NUM}} ({{MONTO_TEXTO}} {{MONEDA_NOMBRE}}) como concepto de merced conductiva por cada día que siga ocupando, en caso de que EL ARRENDATARIO persistiera en continuar ocupando el local sin hacer entrega del mismo a favor de EL ARRENDADOR. Esta cantidad deberá abonarse en moneda nacional el día en que se cumpla con la obligación hasta que se desocupe el local, sin perjuicio de la interposición por EL ARRENDADOR de las acciones legales pertinentes."
        },
        new()
        {
            Numero = "DECIMO QUINTO",
            Cuerpo = "El presente contrato, en cuanto a su validez, interpretación y ejecución estará regido e interpretado conforme a las Leyes vigentes de la República. Las notificaciones judiciales que hubiera podrán llegar indistintamente al domicilio particular de EL ARRENDATARIO o al local alquilado."
        },
        new()
        {
            Numero = "DECIMO SEXTO",
            Cuerpo = "Las partes declaran que en la celebración del presente contrato no ha mediado dolo, error, violencia e intimidación, así mismo cualquier otro hecho que pudiera ser considerado como causal de nulidad y/o anulabilidad, por lo que se ratifican en cada uno de los términos que contiene. El presente contrato se suscribe en la ciudad de Lima, Distrito de La Victoria, primeros días del mes de {{FECHA_INICIO_MES}} del {{FECHA_INICIO_ANNO_TEXTO}}, en dos ejemplares de igual valor y contenido para ambas partes."
        },
    ];
}
