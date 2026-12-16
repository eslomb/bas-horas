Imports System.Linq
Imports System.Web.Security
Imports DTOs.Usuarios
Imports Repositories.Interfaces
Imports Services.Interfaces
Imports Utils

Namespace Services
    Public Class UsuarioService
        Implements IUsuarioService

        Private ReadOnly repo As IUsuarioRepository
        Private ReadOnly datos As IDatosUsuarioRepository

        Public Sub New(repo As IUsuarioRepository, datos As IDatosUsuarioRepository)
            Me.repo = repo
            Me.datos = datos
        End Sub

        Public Function ObtenerPorUserName(userName As String) As UsuarioDTO Implements IUsuarioService.ObtenerPorUserName
            Dim usuario = repo.ObtenerPorUserName(userName)
            Return If(usuario Is Nothing, Nothing, MapearDTO(usuario))
        End Function

        Public Function Listar() As List(Of UsuarioDTO) Implements IUsuarioService.Listar
            Dim usuarios = repo.ObtenerTodos()
            ' Los datos de todos los usuarios en una sola consulta (antes era uno por usuario).
            Dim porUsuario = datos.ObtenerVarios(usuarios.Select(Function(u) u.UserName))
            Return usuarios.Select(Function(u) MapearDTO(u, DatosDe(porUsuario, u.UserName))).ToList()
        End Function

        ' Mismo tope que el formulario de usuarios del frontend.
        Private Const PeriodoMaximo As Int16 = 180

        ' Equipo: usuarios que tienen el Legajo de quien consulta en su lista Dependencia (un usuario puede depender
        ' de varios legajos; ver Utils.ListaDependencias). El match es exacto por legajo, no un Contains sobre el texto.
        ' Sin legajo no hay equipo: si no, entrarían todos los que tienen Dependencia vacía. Única definición de
        ' "equipo": la usan ListarEquipo y el alcance de los reportes.

        Public Function ListarNombresEquipo(userName As String) As List(Of String) Implements IUsuarioService.ListarNombresEquipo
            Dim legajo = If(datos.Obtener(userName).Legajo, "").Trim()
            If legajo = "" Then Return New List(Of String)
            Dim equipo As List(Of String) = datos.ObtenerUserNamesPorDependencia(legajo).
                OrderBy(Function(n) n, StringComparer.OrdinalIgnoreCase).
                ToList()
            ' Al listado de dependientes le agrego el usuario que consulta,
            ' así se resuelve el hack que se había hecho de poner Legajo = Dependencia para que se viera a sí mismo en el listado de su equipo.
            equipo.Add(userName)
            Return equipo
        End Function

        Public Function ListarEquipo(userName As String) As List(Of UsuarioDTO) Implements IUsuarioService.ListarEquipo
            Dim miembros = ListarNombresEquipo(userName).
                Select(Function(n) repo.ObtenerPorUserName(n)).
                Where(Function(u) u IsNot Nothing).
                ToList()

            Dim porUsuario = datos.ObtenerVarios(miembros.Select(Function(u) u.UserName))
            Return miembros.Select(Function(u) MapearDTO(u, DatosDe(porUsuario, u.UserName))).ToList()
        End Function

        ' Cambia solo el PeriodoAbierto de usuarios del equipo. Se valida todo antes de escribir y los cambios se
        ' guardan en un único SaveChanges, así que es todo o nada (con Profile se guardaban de a uno).
        Public Function ActualizarPeriodosEquipo(userName As String, periodos As List(Of PeriodoEquipoInputDTO)) As ResultadoUsuario Implements IUsuarioService.ActualizarPeriodosEquipo
            If periodos Is Nothing OrElse periodos.Count = 0 Then
                Return Invalido("Debe enviar al menos un período.")
            End If

            Dim equipo = ListarEquipo(userName).ToDictionary(Function(u) u.UserName, StringComparer.OrdinalIgnoreCase)
            Dim cambios As New List(Of PeriodoEquipoInputDTO)

            For Each p In periodos
                Dim miembro As UsuarioDTO = Nothing
                If p Is Nothing OrElse String.IsNullOrEmpty(p.UserName) Then
                    Return Invalido("Falta el usuario en uno de los períodos.")
                End If
                If Not equipo.TryGetValue(p.UserName, miembro) Then
                    Return Invalido("El usuario " & p.UserName & " no pertenece a su equipo.")
                End If
                If Not p.PeriodoAbierto.HasValue OrElse p.PeriodoAbierto.Value < 0 OrElse p.PeriodoAbierto.Value > PeriodoMaximo Then
                    Return Invalido("El período de " & miembro.UserName & " debe ser un número entre 0 y " & PeriodoMaximo & ".")
                End If
                If p.PeriodoAbierto.Value <> miembro.PeriodoAbierto Then cambios.Add(p)
            Next

            If cambios.Count > 0 Then
                Dim aGuardar As New List(Of USER_DATA)
                For Each p In cambios
                    Dim actual = datos.Obtener(equipo(p.UserName).UserName)
                    actual.PeriodoAbierto = p.PeriodoAbierto.Value
                    aGuardar.Add(actual)
                Next

                Try
                    datos.GuardarVarios(aGuardar)
                Catch
                    Return Fallo("No se pudo guardar el período de los usuarios. No se guardó ningún cambio.")
                End Try
            End If

            Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.Ok}
        End Function

        Public Function ActualizarPerfilPropio(userName As String, input As ActualizarPerfilPropioInputDTO) As ResultadoUsuario Implements IUsuarioService.ActualizarPerfilPropio
            Dim usuario = repo.ObtenerPorUserName(userName)
            If usuario Is Nothing Then
                Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.NoEncontrado}
            End If

            usuario.Email = input.Email
            usuario.Comment = input.Comentario

            Try
                repo.ActualizarUsuario(usuario)
            Catch
                Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.Fallo, .Mensaje = "No se pudieron guardar los datos."}
            End Try

            Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.Ok, .Usuario = MapearDTO(usuario)}
        End Function

        Public Function ActualizarUsuario(userName As String, input As ActualizarUsuarioInputDTO, usuarioActual As String) As ResultadoUsuario Implements IUsuarioService.ActualizarUsuario
            Dim usuario = repo.ObtenerPorUserName(userName)
            If usuario Is Nothing Then
                Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.NoEncontrado}
            End If

            ' --- Validaciones: ninguna escribe nada, todas antes del primer cambio ---

            Dim rol As String = Nothing
            Dim errorValidacion = ValidarRolYHabilitado(input, rol)
            If errorValidacion IsNot Nothing Then Return errorValidacion

            errorValidacion = ValidarDependencia(input)
            If errorValidacion IsNot Nothing Then Return errorValidacion

            ' La política se chequea acá y no recién al cambiar la clave: ForzarNuevaPassword hace ResetPassword
            ' antes de ChangePassword, así que una clave inválida dejaría la cuenta con una temporal desconocida.
            Dim cambiaPassword = Not String.IsNullOrEmpty(input.Password)
            If cambiaPassword AndAlso Not repo.CumplePoliticaPassword(input.Password) Then
                Return Invalido(MensajePasswordInvalida)
            End If

            Dim habilitado = input.Habilitado.Value
            Dim eraAdministradorActivo = EsAdministradorActivo(usuario)
            Dim pierdeAdministrador = eraAdministradorActivo AndAlso
                                      (Not rol.Equals(Aplicacion.Grupos.Administrador, StringComparison.OrdinalIgnoreCase) OrElse Not habilitado)

            If pierdeAdministrador Then
                If userName.Equals(usuarioActual, StringComparison.OrdinalIgnoreCase) Then
                    Return Conflicto("Un administrador no puede quitarse su propio rol ni deshabilitarse a sí mismo.")
                End If
                If Not HayOtroAdministradorActivo(usuario.UserName) Then
                    Return Conflicto("No se puede dejar al sistema sin ningún administrador habilitado.")
                End If
            End If

            ' --- Escrituras, de la que más probablemente falla a la menos ---
            ' Membership, Profile y Roles no comparten transacción. UpdateUser va primero porque falla con
            ' facilidad (email duplicado, requiresUniqueEmail=true) y no deja nada a medias; el rol va al
            ' final, ya validado que existe, y AsignarRolUnico nunca deja al usuario sin rol. La clave (si viene)
            ' se cambia justo después de UpdateUser, antes del Profile y del rol.

            usuario.Email = input.Email
            usuario.Comment = input.Comentario
            usuario.IsApproved = habilitado

            Try
                repo.ActualizarUsuario(usuario)
            Catch
                Return Fallo("No se pudieron guardar los datos. Verificá que el email no esté en uso por otro usuario.")
            End Try

            If cambiaPassword Then
                Try
                    ' ResetPassword falla en cuentas bloqueadas. Al fijarle una clave nueva a un usuario bloqueado
                    ' se lo desbloquea; no hay otro endpoint para hacerlo.
                    If usuario.IsLockedOut Then repo.Desbloquear(userName)

                    If Not repo.ForzarNuevaPassword(userName, input.Password) Then
                        Return Fallo(MensajePasswordFallida)
                    End If
                Catch
                    Return Fallo(MensajePasswordFallida)
                End Try
            End If

            Dim propios = datos.Obtener(userName)
            AplicarDatos(propios, input)

            Try
                datos.Guardar(propios)
            Catch
                Return Fallo("Se guardaron el email, el estado y la contraseña (si se envió), pero no se pudo guardar el perfil. El rol no se modificó; reintentá la operación.")
            End Try

            ' Clave puesta después de pasar a Hashed: ya no entra en el cambio obligatorio de claves cortas.
            ' Sigue siendo una profile property, así que se marca aparte de USER_DATA.
            If cambiaPassword Then
                Try
                    repo.MarcarPasswordMigrada(userName)
                Catch
                End Try
            End If

            Try
                repo.AsignarRolUnico(userName, rol)
            Catch
                Return Fallo("Se guardaron los datos del usuario, pero no se pudo cambiar el rol. Reintentá la operación.")
            End Try

            Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.Ok, .Usuario = MapearDTO(usuario)}
        End Function

        Public Function CrearUsuario(input As CrearUsuarioInputDTO) As ResultadoUsuario Implements IUsuarioService.CrearUsuario
            ' --- Validaciones: ninguna escribe nada ---

            Dim userName = If(input.UserName, "")
            If String.IsNullOrWhiteSpace(userName) OrElse userName <> userName.Trim() Then
                Return Invalido("El nombre de usuario es obligatorio y no puede tener espacios al inicio ni al final.")
            End If
            If String.IsNullOrEmpty(input.Password) Then
                Return Invalido("La contraseña es obligatoria.")
            End If

            Dim rol As String = Nothing
            Dim errorValidacion = ValidarRolYHabilitado(input, rol)
            If errorValidacion IsNot Nothing Then Return errorValidacion

            errorValidacion = ValidarDependencia(input)
            If errorValidacion IsNot Nothing Then Return errorValidacion

            If repo.ObtenerPorUserName(userName) IsNot Nothing Then
                Return Conflicto("Ya existe un usuario con ese nombre.")
            End If

            Dim habilitado = input.Habilitado.Value

            ' --- Escrituras: CreateUser primero (es la que rechaza clave, usuario o email inválidos o repetidos
            ' sin dejar nada creado). Si algo falla después, se intenta borrar el usuario recién creado. ---

            Dim estado As MembershipCreateStatus
            Dim usuario As MembershipUser

            Try
                usuario = repo.CrearUsuario(userName, input.Password, input.Email, habilitado, estado)
            Catch
                Return Fallo("No se pudo crear el usuario.")
            End Try

            If usuario Is Nothing Then Return ResultadoPorEstadoCreacion(estado)

            Dim paso = "guardar los datos del usuario"
            Try
                usuario.Comment = input.Comentario
                usuario.IsApproved = habilitado
                repo.ActualizarUsuario(usuario)

                paso = "guardar el perfil"
                Dim propios = datos.Obtener(userName)
                AplicarDatos(propios, input)
                datos.Guardar(propios)
                repo.MarcarPasswordMigrada(userName)

                paso = "asignar el rol"
                repo.AsignarRolUnico(userName, rol)
            Catch
                Return RevertirAlta(userName, paso)
            End Try

            Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.Ok, .Usuario = MapearDTO(usuario)}
        End Function

        Public Function CambiarPassword(userName As String, input As CambiarPasswordInputDTO) As ResultadoCambioPassword Implements IUsuarioService.CambiarPassword
            Try
                Dim exito = repo.CambiarPassword(userName, input.PasswordActual, input.PasswordNueva)
                If Not exito Then Return ResultadoCambioPassword.PasswordActualIncorrecta
            Catch ex As Exception When TypeOf ex Is MembershipPasswordException OrElse TypeOf ex Is ArgumentException
                ' SqlMembershipProvider tira ArgumentException si la nueva es más corta que minRequiredPasswordLength.
                Return ResultadoCambioPassword.PasswordNoValida
            Catch
                Return ResultadoCambioPassword.Fallo
            End Try

            ' La clave ya cambió: si no se puede guardar la marca, a lo sumo se le vuelve a pedir el cambio.
            Try
                repo.MarcarPasswordMigrada(userName)
            Catch
            End Try

            Return ResultadoCambioPassword.Ok
        End Function

        Private Shared ReadOnly RolesPermitidos As String() = {
            Aplicacion.Grupos.Basico,
            Aplicacion.Grupos.Avanzado,
            Aplicacion.Grupos.Administrador
        }

        ' Devuelve el nombre canónico del rol (ignora mayúsculas) o Nothing si no es uno de los permitidos.
        Private Shared Function RolValido(rol As String) As String
            If String.IsNullOrWhiteSpace(rol) Then Return Nothing
            Return RolesPermitidos.FirstOrDefault(Function(r) r.Equals(rol.Trim(), StringComparison.OrdinalIgnoreCase))
        End Function

        Private Function EsAdministradorActivo(usuario As MembershipUser) As Boolean
            Return usuario.IsApproved AndAlso
                   repo.ObtenerRoles(usuario.UserName).Contains(Aplicacion.Grupos.Administrador, StringComparer.OrdinalIgnoreCase)
        End Function

        ' Administradores habilitados (aprobados y no bloqueados) distintos del usuario indicado.
        Private Function HayOtroAdministradorActivo(userName As String) As Boolean
            Return repo.ObtenerUsuariosEnRol(Aplicacion.Grupos.Administrador).
                Where(Function(n) Not n.Equals(userName, StringComparison.OrdinalIgnoreCase)).
                Select(Function(n) repo.ObtenerPorUserName(n)).
                Any(Function(u) u IsNot Nothing AndAlso u.IsApproved AndAlso Not u.IsLockedOut)
        End Function

        Private Const MensajePasswordInvalida As String = "La contraseña no cumple con la política requerida."
        Private Const MensajePasswordFallida As String = "Se guardaron el email y el estado, pero no se pudo cambiar la contraseña (puede haber quedado reemplazada por una temporal desconocida). Volvé a asignarla."

        ' Valida Rol y Habilitado (obligatorios en alta y edición) y que el rol exista en el sistema.
        ' Devuelve el resultado de error o Nothing; el nombre canónico del rol sale por rol.
        Private Function ValidarRolYHabilitado(input As ActualizarUsuarioInputDTO, ByRef rol As String) As ResultadoUsuario
            rol = RolValido(input.Rol)
            If rol Is Nothing Then
                Return Invalido("El rol debe ser uno de: " & String.Join(", ", RolesPermitidos) & ".")
            End If
            If Not input.Habilitado.HasValue Then
                Return Invalido("Debe indicar si el usuario está habilitado.")
            End If
            If Not repo.ExisteRol(rol) Then
                Return Fallo("El rol '" & rol & "' no está configurado en el sistema.")
            End If

            Return Nothing
        End Function

        ' Un usuario no puede depender de sí mismo: la Dependencia es la lista de Legajos de sus superiores, así que no
        ' puede incluir el Legajo que se está guardando (mismo criterio de comparación que el equipo: sin espacios ni
        ' mayúsculas). Solo detecta el caso directo; no revisa ciclos entre varios usuarios (A depende de B y B de A).
        Private Shared Function ValidarDependencia(input As ActualizarUsuarioInputDTO) As ResultadoUsuario
            If ListaDependencias.Contiene(input.Dependencia, input.Legajo) Then
                Return Invalido("La dependencia no puede incluir el legajo del propio usuario: un usuario no puede depender de sí mismo.")
            End If

            ' Se valida acá para dar un mensaje claro: si no, EF rechaza el guardado y se ve como un fallo genérico.
            If If(ListaDependencias.Normalizar(input.Dependencia), "").Length > ListaDependencias.LargoMaximo Then
                Return Invalido("La dependencia admite hasta " & ListaDependencias.LargoMaximo & " caracteres: hay demasiados legajos.")
            End If

            Return Nothing
        End Function

        Private Shared Sub AplicarDatos(propios As USER_DATA, input As ActualizarUsuarioInputDTO)
            propios.Legajo = input.Legajo
            propios.Modalidad = input.Modalidad
            propios.Centro = input.Centro
            propios.CUIL = input.CUIL
            propios.Dependencia = input.Dependencia
            propios.PeriodoAbierto = input.PeriodoAbierto
        End Sub

        Private Shared Function ResultadoPorEstadoCreacion(estado As MembershipCreateStatus) As ResultadoUsuario
            Select Case estado
                Case MembershipCreateStatus.InvalidPassword
                    Return Invalido(MensajePasswordInvalida)
                Case MembershipCreateStatus.InvalidUserName
                    Return Invalido("El nombre de usuario no es válido.")
                Case MembershipCreateStatus.InvalidEmail
                    Return Invalido("El email no es válido.")
                Case MembershipCreateStatus.DuplicateUserName
                    Return Conflicto("Ya existe un usuario con ese nombre.")
                Case MembershipCreateStatus.DuplicateEmail
                    Return Conflicto("Ya existe un usuario con ese email.")
                Case Else
                    Return Fallo("No se pudo crear el usuario.")
            End Select
        End Function

        ' El alta falló después de CreateUser: se intenta borrar el usuario para no dejarlo a medias.
        Private Function RevertirAlta(userName As String, paso As String) As ResultadoUsuario
            Dim borrado As Boolean

            ' Membership.DeleteUser se lleva el Profile y los roles, pero no la fila de USER_DATA.
            Try
                datos.Eliminar(userName)
            Catch
            End Try

            Try
                borrado = repo.EliminarUsuario(userName)
            Catch
                borrado = False
            End Try

            If borrado Then
                Return Fallo("No se pudo crear el usuario: falló al " & paso & ". No se creó nada.")
            End If

            Return Fallo("El usuario '" & userName & "' quedó creado a medias: falló al " & paso &
                         " y tampoco se pudo borrar. Revisalo o eliminalo manualmente.")
        End Function

        Private Shared Function Invalido(mensaje As String) As ResultadoUsuario
            Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.Invalido, .Mensaje = mensaje}
        End Function

        Private Shared Function Conflicto(mensaje As String) As ResultadoUsuario
            Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.Conflicto, .Mensaje = mensaje}
        End Function

        Private Shared Function Fallo(mensaje As String) As ResultadoUsuario
            Return New ResultadoUsuario With {.Estado = ResultadoOperacionUsuario.Fallo, .Mensaje = mensaje}
        End Function

        ' ObtenerVarios trae una entrada por usuario pedido; el Obtener es solo una red de seguridad.
        Private Function DatosDe(porUsuario As Dictionary(Of String, USER_DATA), userName As String) As USER_DATA
            Dim propios As USER_DATA = Nothing
            If userName IsNot Nothing AndAlso porUsuario.TryGetValue(userName.Trim(), propios) Then Return propios
            Return datos.Obtener(userName)
        End Function

        Private Function MapearDTO(usuario As MembershipUser) As UsuarioDTO
            Return MapearDTO(usuario, datos.Obtener(usuario.UserName))
        End Function

        ' Los textos sin dato se devuelven como "" y no como null: en USER_DATA son NULL, pero las
        ' profile properties tenían defaultValue="" y el frontend ya recibía la cadena vacía.
        Private Function MapearDTO(usuario As MembershipUser, propios As USER_DATA) As UsuarioDTO
            Dim roles = repo.ObtenerRoles(usuario.UserName)

            Return New UsuarioDTO With {
                .UserName = usuario.UserName,
                .Email = usuario.Email,
                .IsApproved = usuario.IsApproved,
                .Comentario = usuario.Comment,
                .Legajo = If(propios.Legajo, ""),
                .Modalidad = propios.Modalidad,
                .PeriodoAbierto = propios.PeriodoAbierto,
                .Centro = If(propios.Centro, ""),
                .CUIL = If(propios.CUIL, ""),
                .Dependencia = If(propios.Dependencia, ""),
                .Roles = roles.ToList(),
                .PuedeGestionarRemuneraciones = AccesoRemuneraciones.PuedeGestionarRemuneraciones(
                    usuario.UserName, roles.Contains(Aplicacion.Grupos.Administrador, StringComparer.OrdinalIgnoreCase))
            }
        End Function
    End Class
End Namespace
