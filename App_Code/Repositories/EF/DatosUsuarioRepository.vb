Imports System.Linq
Imports Repositories.Interfaces

Namespace Repositories.EF
    ' USER_DATA: los datos de usuario que antes vivian en las profile properties de Membership.
    ' Los valores de texto se guardan normalizados (sin espacios al borde, vacio = NULL) para que
    ' las comparaciones de centro sean un "=" que pueda usar los indices. Dependencia es una lista
    ' de legajos (ver Utils.ListaDependencias).
    Public Class DatosUsuarioRepository
        Implements IDatosUsuarioRepository

        ' A partir de esta cantidad de usuarios pedidos conviene traer la tabla entera y filtrar en
        ' memoria, en vez de armar un IN gigante (SQL Server tiene un tope de 2100 parametros).
        Private Const MaxEnConsulta As Integer = 100

        ' Mismos valores por defecto que tenian las profile properties en Web.config.
        Private Const PeriodoAbiertoPorDefecto As Short = 30

        Private ReadOnly cntx As BASHorasEntities

        Public Sub New(context As BASHorasEntities)
            cntx = context
        End Sub

        Public Function Obtener(userName As String) As USER_DATA Implements IDatosUsuarioRepository.Obtener
            Dim nombre = Normalizar(userName)
            Dim datos As USER_DATA = Nothing
            If nombre IsNot Nothing Then
                datos = cntx.USER_DATA.FirstOrDefault(Function(d) d.UserName = nombre)
            End If

            ' Sin fila se devuelven los valores por defecto, no Nothing: ProfileBase.Create tampoco
            ' devolvia Nothing para un usuario sin perfil, y asi ningun llamador tiene que chequearlo.
            If datos Is Nothing Then Return Predeterminados(nombre)
            Return datos
        End Function

        Public Function ObtenerVarios(userNames As IEnumerable(Of String)) As Dictionary(Of String, USER_DATA) Implements IDatosUsuarioRepository.ObtenerVarios
            Dim resultado As New Dictionary(Of String, USER_DATA)(StringComparer.OrdinalIgnoreCase)
            If userNames Is Nothing Then Return resultado

            Dim pedidos = userNames.
                Select(Function(n) Normalizar(n)).
                Where(Function(n) n IsNot Nothing).
                Distinct(StringComparer.OrdinalIgnoreCase).
                ToList()
            If pedidos.Count = 0 Then Return resultado

            Dim filas As List(Of USER_DATA)
            If pedidos.Count > MaxEnConsulta Then
                filas = cntx.USER_DATA.ToList()
            Else
                filas = cntx.USER_DATA.Where(Function(d) pedidos.Contains(d.UserName)).ToList()
            End If

            Dim buscados As New HashSet(Of String)(pedidos, StringComparer.OrdinalIgnoreCase)
            For Each f In filas
                Dim clave = Normalizar(f.UserName)
                If clave IsNot Nothing AndAlso buscados.Contains(clave) AndAlso Not resultado.ContainsKey(clave) Then
                    resultado(clave) = f
                End If
            Next

            ' Los que no tienen fila entran con los valores por defecto, para que el diccionario
            ' tenga una entrada por cada usuario pedido.
            For Each n In pedidos
                If Not resultado.ContainsKey(n) Then resultado(n) = Predeterminados(n)
            Next
            Return resultado
        End Function

        Public Function ObtenerTodos() As IQueryable(Of USER_DATA) Implements IDatosUsuarioRepository.ObtenerTodos
            Return cntx.USER_DATA.OrderBy(Function(d) d.UserName)
        End Function

        Public Function ObtenerUserNamesPorDependencia(legajo As String) As List(Of String) Implements IDatosUsuarioRepository.ObtenerUserNamesPorDependencia
            Dim buscado = Normalizar(legajo)
            If buscado Is Nothing Then Return New List(Of String)

            ' Dependencia es una lista de legajos separados por coma (Utils.ListaDependencias). El LIKE
            ' de la base (sin distinguir mayusculas) solo acota los candidatos; el match exacto se hace
            ' en memoria, para que el legajo 201 no traiga a quien depende de 2012.
            Return cntx.USER_DATA.
                Where(Function(d) d.Dependencia.Contains(buscado)).
                Select(Function(d) New With {d.UserName, d.Dependencia}).
                ToList().
                Where(Function(d) Utils.ListaDependencias.Contiene(d.Dependencia, buscado)).
                Select(Function(d) d.UserName).
                ToList()
        End Function

        Public Function ExisteConCentro(codCen As String) As Boolean Implements IDatosUsuarioRepository.ExisteConCentro
            Dim buscado = Normalizar(codCen)
            If buscado Is Nothing Then Return False

            Return cntx.USER_DATA.Any(Function(d) d.Centro = buscado)
        End Function

        Public Sub Guardar(datos As USER_DATA) Implements IDatosUsuarioRepository.Guardar
            If datos Is Nothing Then Return
            Dim nombre = Normalizar(datos.UserName)
            If nombre Is Nothing Then Return

            Aplicar(datos)
            cntx.SaveChanges()
        End Sub

        Public Sub GuardarVarios(datos As IEnumerable(Of USER_DATA)) Implements IDatosUsuarioRepository.GuardarVarios
            If datos Is Nothing Then Return

            Dim alguno = False
            For Each d In datos
                If Aplicar(d) Then alguno = True
            Next

            ' Un unico SaveChanges: EF lo manda en una transaccion, asi que es todo o nada.
            If alguno Then cntx.SaveChanges()
        End Sub

        Public Sub Eliminar(userName As String) Implements IDatosUsuarioRepository.Eliminar
            Dim nombre = Normalizar(userName)
            If nombre Is Nothing Then Return

            Dim fila = cntx.USER_DATA.FirstOrDefault(Function(d) d.UserName = nombre)
            If fila Is Nothing Then Return

            cntx.USER_DATA.Remove(fila)
            cntx.SaveChanges()
        End Sub

        ' Fila sin persistir con los mismos valores por defecto que tenian las profile properties.
        Private Shared Function Predeterminados(userName As String) As USER_DATA
            Return New USER_DATA With {
                .UserName = userName,
                .Modalidad = 0,
                .PeriodoAbierto = PeriodoAbiertoPorDefecto
            }
        End Function

        ' Copia los valores sobre la fila del usuario (la crea si no existe), sin guardar todavia.
        ' Devuelve False si no habia nada que aplicar.
        Private Function Aplicar(datos As USER_DATA) As Boolean
            If datos Is Nothing Then Return False
            Dim nombre = Normalizar(datos.UserName)
            If nombre Is Nothing Then Return False

            Dim fila = cntx.USER_DATA.FirstOrDefault(Function(d) d.UserName = nombre)
            If fila Is Nothing Then
                fila = New USER_DATA With {.UserName = nombre}
                cntx.USER_DATA.Add(fila)
            End If

            fila.Legajo = Normalizar(datos.Legajo)
            fila.Modalidad = datos.Modalidad
            fila.Centro = Normalizar(datos.Centro)
            fila.CUIL = Normalizar(datos.CUIL)
            fila.PeriodoAbierto = datos.PeriodoAbierto
            fila.Dependencia = Utils.ListaDependencias.Normalizar(datos.Dependencia)
            Return True
        End Function

        ' Sin espacios al borde; vacio es Nothing, para que "sin dato" sea una sola cosa.
        Private Shared Function Normalizar(valor As String) As String
            If valor Is Nothing Then Return Nothing
            Dim limpio = valor.Trim()
            If limpio = "" Then Return Nothing
            Return limpio
        End Function
    End Class
End Namespace
