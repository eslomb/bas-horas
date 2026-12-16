Imports System.Linq

Namespace Utils
    ' USER_DATA.Dependencia guarda los legajos de los que depende un usuario, separados por coma
    ' (ej. "2012,2389"). Único lugar que define ese formato: lo usan el guardado (DatosUsuarioRepository),
    ' la validación (UsuarioService) y el match de equipo. El frontend lo arma igual (dependenciasDe/unirDependencias).
    Public NotInheritable Class ListaDependencias
        Private Sub New()
        End Sub

        Public Const Separador As String = ","

        ' Mismo largo que la columna (USER_DATA_DEPENDENCIA_MULTIPLE.sql y MaxLength en el EDMX).
        Public Const LargoMaximo As Integer = 200

        ' Legajos sin espacios al borde, sin vacíos y sin repetidos (sin distinguir mayúsculas), en el orden recibido.
        Public Shared Function Parsear(valor As String) As List(Of String)
            If String.IsNullOrWhiteSpace(valor) Then Return New List(Of String)
            Return valor.Split(Separador.ToCharArray()).
                Select(Function(l) l.Trim()).
                Where(Function(l) l <> "").
                Distinct(StringComparer.OrdinalIgnoreCase).
                ToList()
        End Function

        ' Forma canónica para guardar; Nothing si no queda ningún legajo ("sin dato" es NULL en USER_DATA).
        Public Shared Function Unir(legajos As IEnumerable(Of String)) As String
            Dim limpios = Parsear(If(legajos Is Nothing, Nothing, String.Join(Separador, legajos)))
            If limpios.Count = 0 Then Return Nothing
            Return String.Join(Separador, limpios)
        End Function

        Public Shared Function Normalizar(valor As String) As String
            Return Unir(Parsear(valor))
        End Function

        ' Match exacto de un legajo contra la lista: "201" no está en "2012,2389".
        Public Shared Function Contiene(valor As String, legajo As String) As Boolean
            Dim buscado = If(legajo, "").Trim()
            If buscado = "" Then Return False
            Return Parsear(valor).Contains(buscado, StringComparer.OrdinalIgnoreCase)
        End Function
    End Class
End Namespace
