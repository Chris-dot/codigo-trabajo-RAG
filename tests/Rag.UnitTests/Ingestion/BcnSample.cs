using Rag.Ingestion.Parsing;

namespace Rag.UnitTests.Ingestion;

/// <summary>
/// Lines laid out like text extracted from a BCN (leychile.cl) PDF of the Código del Trabajo,
/// including page furniture and amendment notes. Article text is abbreviated.
/// </summary>
internal static class BcnSample
{
    public static IReadOnlyList<SourceLine> Lines { get; } =
    [
        new(1, "DFL 1, TRABAJO (2002)"),
        new(1, "Decreto con Fuerza de Ley 1"),
        new(1, "FIJA EL TEXTO REFUNDIDO, COORDINADO Y SISTEMATIZADO DEL CODIGO"),
        new(1, "Fíjase el siguiente texto refundido del Código del Trabajo:"),
        new(1, "TITULO PRELIMINAR"),
        new(1, "Artículo 1.o Las relaciones laborales entre los empleadores y los"),
        new(1, "trabajadores se regularán por este Código y por sus leyes complementarias."),
        new(1, "L. 19.759"),
        new(1, "Biblioteca del Congreso Nacional de Chile - www.leychile.cl - documento generado el 16-Feb-2024 página 1 de 308"),
        new(2, "DFL 1, TRABAJO (2002)"),
        new(2, "Art. 2o Reconócese la función social que cumple el traba-"),
        new(2, "jo y la libertad de las personas para contratar."),
        new(2, "Ley 20940"),
        new(2, "Art. 1 N° 1 D.O. 08.09.2016"),
        new(2, "https://www.leychile.cl/"),
        new(2, "LIBRO I"),
        new(2, "DEL CONTRATO INDIVIDUAL DE TRABAJO Y DE LA CAPACITACION LABORAL"),
        new(2, "TITULO I"),
        new(2, "Del contrato individual de trabajo"),
        new(2, "Capítulo I"),
        new(2, "NORMAS GENERALES"),
        new(3, "Art. 7°. Contrato individual de trabajo es una convención por la cual el empleador y el"),
        new(3, "trabajador se obligan recíprocamente, según el"),
        new(3, "Título II del Libro I del presente Código."),
        new(3, "Art. 18 Otórgase el plazo de dos años."),
        new(3, "Art. 23 Bis. En los casos en que la nave"),
        new(3, "Libro IV del presente Código, las organizaciones sindicales."),
        new(3, "Art. 64 Bis. DEROGADO"),
        new(3, "Artículo 145-A.- El presente Capítulo regula la"),
        new(3, "Art. 152 quáter G.- Las empresas deberán contar con un protocolo de prevención."),
        new(3, "Artículo 152 quáter O bis.- El empleador deberá informar."),
        new(4, "TITULO V"),
        new(4, "DE LA TERMINACION DEL CONTRATO DE TRABAJO Y ESTABILIDAD EN EL EMPLEO"),
        new(4, "Art. 159. El contrato de trabajo terminará en los siguientes casos:"),
        new(4, "1.- Mutuo acuerdo de las partes."),
        new(4, "Art. 162. Si el contrato terminare por aplicación de una o más causales"),
        new(4, "del artículo 160, deberá comunicarse por escrito; según el"),
        new(4, "Art. 7°. del presente Código."),
        new(5, "ARTICULOS TRANSITORIOS"),
        new(5, "Art. 1o Las disposiciones de este Código entrarán en vigencia."),
        new(5, "Art. 2o Los trabajadores con contrato vigente."),
    ];
}
