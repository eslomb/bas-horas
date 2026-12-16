Imports System.Web.Http
Imports System.Net
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports Auth
Imports DTOs.Reportes
Imports Services.Interfaces

<JwtAuthorize>
Public Class ReportesController
    Inherits ControladorApiBase

    Private ReadOnly servicioGuardados As IReporteGuardadoService
    Private ReadOnly servicioRegistros As IReporteRegistrosService
    Private ReadOnly servicioAlcance As IReporteAlcanceService

    Public Sub New(servicioGuardados As IReporteGuardadoService, servicioRegistros As IReporteRegistrosService, servicioAlcance As IReporteAlcanceService)
        Me.servicioGuardados = servicioGuardados
        Me.servicioRegistros = servicioRegistros
        Me.servicioAlcance = servicioAlcance
    End Sub

    ' Usuarios que quien llama puede elegir como DeUsuario de un reporte (Administrador: habilitados;
    ' Avanzado: él y su equipo; Basico: lista vacía). Ver ReporteAlcanceService.
    <HttpGet>
    <Route("reportes/usuarios")>
    Public Function ListarUsuariosSeleccionables() As IHttpActionResult
        Dim usuario = ObtenerUsuarioActual()
        If String.IsNullOrEmpty(usuario) Then Return Unauthorized()

        Return Ok(servicioAlcance.ListarUsuariosSeleccionables(usuario))
    End Function

    <HttpGet>
    <Route("reportes")>
    Public Function Listar() As IHttpActionResult
        Dim usuario = ObtenerUsuarioActual()
        If String.IsNullOrEmpty(usuario) Then Return Unauthorized()

        Return Ok(servicioGuardados.Listar(usuario))
    End Function

    <HttpGet>
    <Route("reportes/{id:guid}")>
    Public Function ObtenerPorId(id As Guid) As IHttpActionResult
        Dim usuario = ObtenerUsuarioActual()
        If String.IsNullOrEmpty(usuario) Then Return Unauthorized()

        Dim resultado = servicioGuardados.ObtenerPorId(id, usuario)

        Select Case resultado.Estado
            Case ResultadoOperacionReporte.NoEncontrado
                Return NotFound()
            Case ResultadoOperacionReporte.Prohibido
                Return StatusCode(HttpStatusCode.Forbidden)
            Case Else
                Return Ok(resultado.Reporte)
        End Select
    End Function

    Private Const TamanioPaginaPorDefecto As Integer = 50
    Private Const TamanioPaginaMaximo As Integer = 1000

    ' Registros del reporte, paginados. Qué registros y qué campos se devuelven depende del rol/usuario (ver ReporteRegistrosService).
    ' Mismas reglas de paginado que GET api/registros: valores fuera de rango se ajustan en vez de dar 400.
    ' orden (FechaActividad, Actividad, CodActividad, Producto, Centro, Usuario; otro valor o vacío = FechaActividad) y desc (default true) solo afectan
    ' a este endpoint: /exportar mantiene el orden del SP.
    <HttpGet>
    <Route("reportes/{id:guid}/registros")>
    Public Function ObtenerRegistros(id As Guid, Optional pagina As Integer = 1, Optional tamanioPagina As Integer = TamanioPaginaPorDefecto,
                                     Optional orden As String = Nothing, Optional desc As Boolean = True) As IHttpActionResult
        Dim usuario = ObtenerUsuarioActual()
        If String.IsNullOrEmpty(usuario) Then Return Unauthorized()

        If pagina < 1 Then pagina = 1
        ' 0 = todos en una sola respuesta (sin el máximo); negativo = valor por defecto.
        If tamanioPagina < 0 Then tamanioPagina = TamanioPaginaPorDefecto
        If tamanioPagina > TamanioPaginaMaximo Then tamanioPagina = TamanioPaginaMaximo

        Dim resultado = servicioRegistros.ObtenerRegistros(id, usuario, pagina, tamanioPagina, orden, desc)

        Select Case resultado.Estado
            Case ResultadoOperacionReporte.NoEncontrado
                Return NotFound()
            Case ResultadoOperacionReporte.Prohibido
                Return Prohibido(resultado.Mensaje)
            Case Else
                Return Ok(resultado.Registros)
        End Select
    End Function

    ' Los mismos registros (y columnas) que /registros, como .xlsx.
    <HttpGet>
    <Route("reportes/{id:guid}/exportar")>
    Public Function Exportar(id As Guid) As IHttpActionResult
        Dim usuario = ObtenerUsuarioActual()
        If String.IsNullOrEmpty(usuario) Then Return Unauthorized()

        Dim resultado = servicioRegistros.Exportar(id, usuario)

        Select Case resultado.Estado
            Case ResultadoOperacionReporte.NoEncontrado
                Return NotFound()
            Case ResultadoOperacionReporte.Prohibido
                Return Prohibido(resultado.Mensaje)
            Case ResultadoOperacionReporte.Fallo
                Return Content(HttpStatusCode.InternalServerError, New With {.mensaje = resultado.Mensaje})
            Case Else
                Dim respuesta As New HttpResponseMessage(HttpStatusCode.OK) With {
                    .Content = New ByteArrayContent(resultado.Archivo)
                }
                respuesta.Content.Headers.ContentType = New MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
                respuesta.Content.Headers.ContentDisposition = New ContentDispositionHeaderValue("attachment") With {
                    .FileName = resultado.NombreArchivo
                }
                Return ResponseMessage(respuesta)
        End Select
    End Function

    Private Function Prohibido(mensaje As String) As IHttpActionResult
        If String.IsNullOrEmpty(mensaje) Then Return StatusCode(HttpStatusCode.Forbidden)
        Return Content(HttpStatusCode.Forbidden, New With {.mensaje = mensaje})
    End Function

    <HttpPost>
    <Route("reportes")>
    Public Function Crear(<FromBody> input As ReporteGuardadoInputDTO) As IHttpActionResult
        Dim usuario = ObtenerUsuarioActual()
        If String.IsNullOrEmpty(usuario) Then Return Unauthorized()
        If input Is Nothing Then Return BadRequest("Debe enviar los datos del reporte.")

        Dim resultado = servicioGuardados.Crear(usuario, input)

        Select Case resultado.Estado
            Case ResultadoOperacionReporte.Prohibido
                Return Prohibido(resultado.Mensaje)
            Case ResultadoOperacionReporte.Fallo
                Return Content(HttpStatusCode.InternalServerError, resultado.Mensaje)
            Case Else
                Return Ok(resultado.Reporte)
        End Select
    End Function

    <HttpPut>
    <Route("reportes/{id:guid}")>
    Public Function Actualizar(id As Guid, <FromBody> input As ReporteGuardadoInputDTO) As IHttpActionResult
        Dim usuario = ObtenerUsuarioActual()
        If String.IsNullOrEmpty(usuario) Then Return Unauthorized()
        If input Is Nothing Then Return BadRequest("Debe enviar los datos del reporte.")

        Dim resultado = servicioGuardados.Actualizar(id, usuario, input)

        Select Case resultado.Estado
            Case ResultadoOperacionReporte.NoEncontrado
                Return NotFound()
            Case ResultadoOperacionReporte.Prohibido
                Return Prohibido(resultado.Mensaje)
            Case ResultadoOperacionReporte.Fallo
                Return Content(HttpStatusCode.InternalServerError, resultado.Mensaje)
            Case Else
                Return Ok(resultado.Reporte)
        End Select
    End Function

    <HttpDelete>
    <Route("reportes/{id:guid}")>
    Public Function Eliminar(id As Guid) As IHttpActionResult
        Dim usuario = ObtenerUsuarioActual()
        If String.IsNullOrEmpty(usuario) Then Return Unauthorized()

        Dim resultado = servicioGuardados.Eliminar(id, usuario)

        Select Case resultado.Estado
            Case ResultadoOperacionReporte.NoEncontrado
                Return NotFound()
            Case ResultadoOperacionReporte.Prohibido
                Return StatusCode(HttpStatusCode.Forbidden)
            Case ResultadoOperacionReporte.Fallo
                Return Content(HttpStatusCode.InternalServerError, resultado.Mensaje)
            Case Else
                Return Ok()
        End Select
    End Function

End Class
