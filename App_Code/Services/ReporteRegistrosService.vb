Imports System.Linq
Imports DTOs.Reportes
Imports Repositories.Interfaces
Imports Services.Interfaces
Imports Utils

Namespace Services
    ' Registros de un reporte guardado (spReporteGeneral con los filtros del reporte), según quién los pide:
    '  - Qué registros ve (rol, ver ReporteAlcanceService):
    '      Basico        -> solo los propios (DeUsuario y DeCentro del reporte se ignoran).
    '      Avanzado      -> los propios y los de su equipo (403 si DeUsuario está fuera; DeCentro se ignora).
    '      Administrador -> todos (o solo DeUsuario si el reporte lo define), filtrado por DeCentro si lo tiene.
    '  - Qué campos ve (nivel): Basico < Avanzado (Avanzado/Administrador) < Full (usuarios de Utils.AccesoRemuneraciones).
    ' Legajo, CUIL, Jornada y Centro los trae el propio SP desde USER_DATA (antes venían en NULL y
    ' había que leer el Profile de cada usuario, uno por uno).
    Public Class ReporteRegistrosService
        Implements IReporteRegistrosService

        ' Orden de las primeras columnas del Excel (el resto sigue el orden de los DTOs). Basico no tiene Usuario/Legajo/CUIL y se saltean.
        Private Shared ReadOnly ColumnasExcelPrimero As String() = {"FechaActividad", "Usuario", "Legajo", "CUIL", "Jornada"}

        Private ReadOnly reportes As IReporteGuardadoRepository
        Private ReadOnly reporteGeneral As IReporteGeneralRepository
        Private ReadOnly remuneraciones As IRemuneracionRepository
        Private ReadOnly diasHabiles As IDiaHabilRepository
        Private ReadOnly alcanceReportes As IReporteAlcanceService

        Public Sub New(reportes As IReporteGuardadoRepository,
                       reporteGeneral As IReporteGeneralRepository,
                       remuneraciones As IRemuneracionRepository,
                       diasHabiles As IDiaHabilRepository,
                       alcanceReportes As IReporteAlcanceService)
            Me.reportes = reportes
            Me.reporteGeneral = reporteGeneral
            Me.remuneraciones = remuneraciones
            Me.diasHabiles = diasHabiles
            Me.alcanceReportes = alcanceReportes
        End Sub

        ' Resultado de Preparar: filas ya filtradas por rol y centro, listas para paginar/mapear.
        Private Class Consulta
            Public Filas As List(Of spReporteGeneral_Result)
            Public Nivel As NivelDetalleReporte
            Public Titulo As String
        End Class

        Public Function ObtenerRegistros(id As Guid, usuario As String, pagina As Integer, tamanioPagina As Integer,
                                         orden As String, descendente As Boolean) As ResultadoReporte Implements IReporteRegistrosService.ObtenerRegistros
            Dim consulta As Consulta = Nothing
            Dim rechazo = Preparar(id, usuario, consulta)
            If rechazo IsNot Nothing Then Return rechazo

            ' Ordenar antes de paginar, con desempate determinista, para no repetir ni saltear filas entre páginas.
            Dim ordenadas As IEnumerable(Of spReporteGeneral_Result) = Ordenar(consulta.Filas, orden, descendente, consulta.Nivel)

            ' tamanioPagina = 0: todos los registros en una única página (se ignora la página pedida).
            If tamanioPagina = 0 Then
                pagina = 1
                tamanioPagina = consulta.Filas.Count
            Else
                ordenadas = ordenadas.Skip((pagina - 1) * tamanioPagina).Take(tamanioPagina)
            End If

            Dim filasPagina = ordenadas.ToList()

            ' Mapeo solo para la página pedida (los datos del usuario ya vienen en cada fila del SP).
            Return New ResultadoReporte With {
                .Estado = ResultadoOperacionReporte.Ok,
                .Registros = New DTOs.ResultadoPaginado(Of RegistroReporteBasicoDTO) With {
                    .Items = Mapear(filasPagina, consulta.Nivel),
                    .TotalRegistros = consulta.Filas.Count,
                    .Pagina = pagina,
                    .TamanioPagina = tamanioPagina
                }
            }
        End Function

        ' Columnas por las que se puede ordenar /registros: lista cerrada (el texto que llega nunca se usa para
        ' reflexión). Para sumar una, agregar un Case que devuelva el campo de spReporteGeneral_Result. Si la
        ' columna no está o el nivel de quien pide no la incluye, se ordena por FechaActividad.
        ' Desempate: por un texto, FechaActividad desc y después IDReg desc; por fecha, IDReg desc.
        Private Shared Function Ordenar(filas As List(Of spReporteGeneral_Result), orden As String, descendente As Boolean,
                                        nivel As NivelDetalleReporte) As IOrderedEnumerable(Of spReporteGeneral_Result)
            Dim campo As Func(Of spReporteGeneral_Result, String) = Nothing

            Select Case If(orden, "").Trim().ToLowerInvariant()
                Case "actividad"
                    campo = Function(f) f.ACTIVIDAD
                Case "codactividad"
                    campo = Function(f) f.COD_ACTIVIDAD
                Case "producto"
                    campo = Function(f) f.PRODUCTO
                Case "centro"
                    campo = Function(f) f.CENTRO
                Case "usuario"
                    ' Solo si el nivel muestra el campo: un Basico no ve la columna Usuario.
                    If nivel <> NivelDetalleReporte.Basico Then campo = Function(f) f.USUARIO
            End Select

            If campo Is Nothing Then
                Dim porFecha = If(descendente,
                                  filas.OrderByDescending(Function(f) f.FECHA_ACTIVIDAD),
                                  filas.OrderBy(Function(f) f.FECHA_ACTIVIDAD))
                Return porFecha.ThenByDescending(Function(f) f.IDReg)
            End If

            Dim porCampo = If(descendente,
                              filas.OrderByDescending(campo, StringComparer.CurrentCultureIgnoreCase),
                              filas.OrderBy(campo, StringComparer.CurrentCultureIgnoreCase))
            Return porCampo.
                ThenByDescending(Function(f) f.FECHA_ACTIVIDAD).
                ThenByDescending(Function(f) f.IDReg)
        End Function

        ' Todas las filas, sin paginar, en el orden del SP.
        Public Function Exportar(id As Guid, usuario As String) As ResultadoReporte Implements IReporteRegistrosService.Exportar
            Dim consulta As Consulta = Nothing
            Dim rechazo = Preparar(id, usuario, consulta)
            If rechazo IsNot Nothing Then Return rechazo

            Try
                Dim registros = Mapear(consulta.Filas, consulta.Nivel)
                Return New ResultadoReporte With {
                    .Estado = ResultadoOperacionReporte.Ok,
                    .Archivo = ExportadorExcel.Generar(registros, TipoDTO(consulta.Nivel), "Registros", ColumnasExcelPrimero),
                    .NombreArchivo = NombreArchivo(consulta.Titulo)
                }
            Catch
                Return New ResultadoReporte With {.Estado = ResultadoOperacionReporte.Fallo, .Mensaje = "No se pudo generar el archivo Excel."}
            End Try
        End Function

        ' Valida el reporte (existe, es propio, DeUsuario permitido), ejecuta el SP y filtra por rol y centro.
        ' Devuelve Nothing y deja la consulta armada; si no, el resultado de rechazo.
        Private Function Preparar(id As Guid, usuario As String, ByRef consulta As Consulta) As ResultadoReporte
            Dim reporte = reportes.ObtenerPorId(id)

            If reporte Is Nothing Then
                Return New ResultadoReporte With {.Estado = ResultadoOperacionReporte.NoEncontrado}
            End If

            If Not reporte.Usuario.Equals(usuario, StringComparison.OrdinalIgnoreCase) Then
                Return New ResultadoReporte With {.Estado = ResultadoOperacionReporte.Prohibido}
            End If

            Dim alcance = alcanceReportes.ObtenerAlcance(usuario)

            ' Usuario que se le pasa al SP (Nothing = todos).
            Dim usuarioSP As String

            If alcance.EsAdministrador Then
                usuarioSP = reporte.DeUsuario
            ElseIf alcance.EsAvanzado Then
                If reporte.DeUsuario IsNot Nothing AndAlso Not alcance.Permite(reporte.DeUsuario) Then
                    Return New ResultadoReporte With {
                        .Estado = ResultadoOperacionReporte.Prohibido,
                        .Mensaje = AlcanceReporte.MensajeFueraDeAlcance
                    }
                End If
                usuarioSP = reporte.DeUsuario
            Else
                usuarioSP = usuario
            End If

            ' El SP trata 0 como "todos" en producto/actividad.
            Dim filas = reporteGeneral.EjecutarReporteGeneral(reporte.Desde, reporte.Hasta, usuarioSP,
                                                              If(reporte.Producto_id, 0), If(reporte.Actividad_id, 0), reporte.CodPais)

            ' Avanzado: solo él y su equipo. Basico: el SP ya filtró por él.
            If Not alcance.EsAdministrador Then
                filas = filas.Where(Function(f) alcance.Permite(f.USUARIO)).ToList()
            End If

            ' DeCentro solo cuenta para el Administrador (a los demás se les ignora aunque el reporte guardado lo traiga).
            ' El centro de cada fila lo trae el SP desde USER_DATA; es el centro actual del usuario.
            If alcance.EsAdministrador AndAlso Not String.IsNullOrWhiteSpace(reporte.DeCentro) Then
                Dim centros As New HashSet(Of String)(reporte.DeCentro.Replace(" ", "").Split(","c), StringComparer.OrdinalIgnoreCase)
                filas = filas.Where(Function(f) centros.Contains(If(f.CENTRO, "").Trim())).ToList()
            End If

            consulta = New Consulta With {
                .Filas = filas,
                .Nivel = DeterminarNivel(usuario, alcance.EsAdministrador OrElse alcance.EsAvanzado),
                .Titulo = reporte.Titulo
            }
            Return Nothing
        End Function

        Private Shared Function DeterminarNivel(usuario As String, esAvanzadoOAdmin As Boolean) As NivelDetalleReporte
            If AccesoRemuneraciones.EsNivelFull(usuario) Then Return NivelDetalleReporte.Full
            If esAvanzadoOAdmin Then Return NivelDetalleReporte.Avanzado
            Return NivelDetalleReporte.Basico
        End Function

        Private Shared Function TipoDTO(nivel As NivelDetalleReporte) As Type
            Select Case nivel
                Case NivelDetalleReporte.Full : Return GetType(RegistroReporteFullDTO)
                Case NivelDetalleReporte.Avanzado : Return GetType(RegistroReporteAvanzadoDTO)
                Case Else : Return GetType(RegistroReporteBasicoDTO)
            End Select
        End Function

        Private Function Mapear(filas As List(Of spReporteGeneral_Result),
                                nivel As NivelDetalleReporte) As List(Of RegistroReporteBasicoDTO)
            ' Remuneraciones y días hábiles solo hacen falta para el nivel Full.
            Dim diasPorMes As Dictionary(Of Integer, Integer) = Nothing
            Dim remuneracionesPorMes As Dictionary(Of String, Decimal) = Nothing
            If nivel = NivelDetalleReporte.Full AndAlso filas.Count > 0 Then
                diasPorMes = CargarDiasHabiles()
                remuneracionesPorMes = CargarRemuneraciones(filas)
            End If

            Dim lista As New List(Of RegistroReporteBasicoDTO)(filas.Count)

            For Each f In filas
                Dim dto = CType(Activator.CreateInstance(TipoDTO(nivel)), RegistroReporteBasicoDTO)

                dto.IDReg = f.IDReg
                dto.FechaActividad = f.FECHA_ACTIVIDAD
                dto.Centro = f.CENTRO
                dto.CodActividad = f.COD_ACTIVIDAD
                dto.Actividad = f.ACTIVIDAD
                dto.Pais = f.PAIS
                dto.IdProducto = f.ID_PRODUCTO
                dto.Producto = f.PRODUCTO
                dto.Horas = f.HORAS
                dto.Minutos = f.MINUTOS
                dto.Observaciones = f.OBSERVACIONES

                Dim avanzado = TryCast(dto, RegistroReporteAvanzadoDTO)
                If avanzado IsNot Nothing Then
                    avanzado.Usuario = f.USUARIO
                    avanzado.Legajo = f.LEGAJO
                    avanzado.CUIL = f.CUIL
                    avanzado.Jornada = f.JORNADA
                End If

                Dim full = TryCast(dto, RegistroReporteFullDTO)
                If full IsNot Nothing Then CompletarCostos(full, diasPorMes, remuneracionesPorMes)

                lista.Add(dto)
            Next

            Return lista
        End Function

        ' Costo: ver Utils.CostoTarea (vacío si falta algún dato).
        Private Shared Sub CompletarCostos(dto As RegistroReporteFullDTO,
                                           diasPorMes As Dictionary(Of Integer, Integer),
                                           remuneracionesPorMes As Dictionary(Of String, Decimal))
            Dim duracion = CostoTarea.Duracion(dto.Horas, dto.Minutos)
            dto.DuracionTarea = Math.Round(duracion, 2)

            Dim fecha = dto.FechaActividad
            Dim dias As Integer
            If diasPorMes.TryGetValue(ClaveMes(fecha.Year, fecha.Month), dias) Then dto.DiasHabiles = dias

            Dim remuneracion As Decimal
            If dto.Usuario IsNot Nothing AndAlso
               remuneracionesPorMes.TryGetValue(ClaveRemuneracion(dto.Usuario, fecha.Year, fecha.Month), remuneracion) Then
                dto.Remuneracion = remuneracion
            End If

            dto.CostoTarea = CostoTarea.Calcular(dto.Remuneracion, dto.DiasHabiles, dto.Jornada, duracion)
        End Sub

        Private Function CargarDiasHabiles() As Dictionary(Of Integer, Integer)
            Dim resultado As New Dictionary(Of Integer, Integer)
            For Each d In diasHabiles.ObtenerTodos().ToList()
                resultado(ClaveMes(d.Anio, d.Mes)) = d.CantDias
            Next
            Return resultado
        End Function

        ' Se acota por el rango de años de las filas (la tabla es chica: usuarios x meses).
        Private Function CargarRemuneraciones(filas As List(Of spReporteGeneral_Result)) As Dictionary(Of String, Decimal)
            Dim desde = filas.Min(Function(f) f.FECHA_ACTIVIDAD).Year
            Dim hasta = filas.Max(Function(f) f.FECHA_ACTIVIDAD).Year

            Dim resultado As New Dictionary(Of String, Decimal)(StringComparer.OrdinalIgnoreCase)
            For Each r In remuneraciones.ListarRemuneraciones().Where(Function(x) x.Anio >= desde AndAlso x.Anio <= hasta).ToList()
                resultado(ClaveRemuneracion(r.Usuario, r.Anio, r.Mes)) = r.Remuneracion
            Next
            Return resultado
        End Function

        Private Shared Function ClaveMes(anio As Integer, mes As Integer) As Integer
            Return anio * 100 + mes
        End Function

        Private Shared Function ClaveRemuneracion(usuario As String, anio As Integer, mes As Integer) As String
            Return usuario.Trim() & "|" & anio & "|" & mes
        End Function

        Private Shared Function NombreArchivo(titulo As String) As String
            Dim nombre = If(String.IsNullOrWhiteSpace(titulo), "Reporte", titulo.Trim())
            For Each c In System.IO.Path.GetInvalidFileNameChars()
                nombre = nombre.Replace(c, "_"c)
            Next
            Return nombre & ".xlsx"
        End Function
    End Class
End Namespace
