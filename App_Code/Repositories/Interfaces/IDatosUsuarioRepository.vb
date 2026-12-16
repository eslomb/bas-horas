Imports System.Linq

Namespace Repositories.Interfaces
    ' Datos adicionales de cada usuario (tabla USER_DATA). Reemplaza a las profile properties de
    ' Membership, que solo se podian leer de a un usuario a la vez: de ahi los metodos en lote.
    ' PasswordMigrada no esta aca: sigue siendo una profile property (ver IUsuarioRepository).
    Public Interface IDatosUsuarioRepository
        ' Nunca devuelve Nothing: si el usuario no tiene fila, devuelve una instancia sin persistir
        ' con los valores por defecto, igual que hacia ProfileBase.Create.
        Function Obtener(userName As String) As USER_DATA

        ' Los datos de varios usuarios en una sola consulta, por UserName sin distinguir mayusculas.
        ' Devuelve una entrada por cada usuario pedido: los que no tienen fila vienen con los valores
        ' por defecto, igual que Obtener, asi que el llamador nunca tiene que chequear si esta.
        Function ObtenerVarios(userNames As IEnumerable(Of String)) As Dictionary(Of String, USER_DATA)

        Function ObtenerTodos() As IQueryable(Of USER_DATA)

        ' Equipo de un usuario: los que tienen su legajo en la lista Dependencia (match exacto por legajo).
        Function ObtenerUserNamesPorDependencia(legajo As String) As List(Of String)

        ' Si algun usuario tiene ese centro (la baja de un centro responde 409 si esta en uso).
        Function ExisteConCentro(codCen As String) As Boolean

        ' Alta o modificacion segun exista la fila: un usuario puede no tenerla todavia.
        Sub Guardar(datos As USER_DATA)

        ' Varios usuarios en un solo SaveChanges: o se guardan todos o no se guarda ninguno.
        Sub GuardarVarios(datos As IEnumerable(Of USER_DATA))

        Sub Eliminar(userName As String)
    End Interface
End Namespace
