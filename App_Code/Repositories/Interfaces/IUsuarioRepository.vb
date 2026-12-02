Namespace Repositories.Interfaces
    Public Interface IUsuarioRepository
        Function ObtenerTodos() As List(Of MembershipUser)
        Function ObtenerPorUserName(userName As String) As MembershipUser
        Function ObtenerPorEmail(email As String) As MembershipUser
        Function ObtenerRoles(userName As String) As String()
        Function CrearUsuario(userName As String, password As String, email As String, habilitado As Boolean, ByRef estado As System.Web.Security.MembershipCreateStatus) As MembershipUser
        Function EliminarUsuario(userName As String) As Boolean
        Function Desbloquear(userName As String) As Boolean
        Function CumplePoliticaPassword(password As String) As Boolean
        Function ExisteRol(rol As String) As Boolean
        Function ObtenerUsuariosEnRol(rol As String) As String()
        Sub AsignarRolUnico(userName As String, rol As String)
        Sub ActualizarUsuario(usuario As MembershipUser)
        Function CambiarPassword(userName As String, passwordActual As String, passwordNueva As String) As Boolean
        Function ForzarNuevaPassword(userName As String, nuevaPassword As String) As Boolean
        ' Lo unico que sigue viviendo en las profile properties de Membership: los demas datos de
        ' usuario estan en USER_DATA (ver IDatosUsuarioRepository).
        Function EsPasswordMigrada(userName As String) As Boolean
        Sub MarcarPasswordMigrada(userName As String)
    End Interface
End Namespace
