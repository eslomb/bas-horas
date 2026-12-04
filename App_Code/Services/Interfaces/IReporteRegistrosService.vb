Imports DTOs.Reportes

Namespace Services.Interfaces
    Public Interface IReporteRegistrosService
        ' Ejecuta el reporte guardado y devuelve una página de sus registros (Registros), con los campos que corresponden a quien lo pide.
        ' orden: nombre de columna de una lista cerrada (ver ReporteRegistrosService.Ordenar); si no es válido, FechaActividad.
        Function ObtenerRegistros(id As Guid, usuario As String, pagina As Integer, tamanioPagina As Integer,
                                  orden As String, descendente As Boolean) As ResultadoReporte
        ' Todos los registros, sin paginar, como .xlsx (Archivo + NombreArchivo).
        Function Exportar(id As Guid, usuario As String) As ResultadoReporte
    End Interface
End Namespace
