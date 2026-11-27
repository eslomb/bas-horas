<%@ Application Language="VB" %>

<script runat="server">

    Sub Application_Start(ByVal sender As Object, ByVal e As EventArgs)
        ' Code that runs on application startup

        '1. AGREGAR ESTA LÍNEA (Debe ir al principio del Application_Start)
        System.Web.Http.GlobalConfiguration.Configure(AddressOf WebApiConfig.Register)
        'Membership.Provider.ApplicationName = "/"

        ' 2. Aquí abajo quedará el código que ya tenías para WebForms, por ejemplo:
        ' RouteConfig.RegisterRoutes(RouteTable.Routes)
        ' BundleConfig.RegisterBundles(BundleTable.Bundles)

    End Sub

    Sub Application_End(ByVal sender As Object, ByVal e As EventArgs)
        ' Code that runs on application shutdown
    End Sub

    Sub Application_Error(ByVal sender As Object, ByVal e As EventArgs)
        ' Code that runs when an unhandled error occurs
    End Sub

    Sub Session_Start(ByVal sender As Object, ByVal e As EventArgs)
        ' Code that runs when a new session is started
    End Sub

    Sub Session_End(ByVal sender As Object, ByVal e As EventArgs)
        ' Code that runs when a session ends. 
        ' Note: The Session_End event is raised only when the sessionstate mode
        ' is set to InProc in the Web.config file. If session mode is set to StateServer 
        ' or SQLServer, the event is not raised.
    End Sub

    Protected Sub Application_AuthenticateRequest(ByVal sender As Object, ByVal e As EventArgs)
        Dim authHeader As String = Request.Headers("Authorization")

        If Not String.IsNullOrEmpty(authHeader) AndAlso authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) Then
            Dim tokenString As String = authHeader.Substring(7).Trim()

            Try
                Dim secretKey As String = System.Configuration.ConfigurationManager.AppSettings("JwtSecretKey")
                Dim issuer As String = System.Configuration.ConfigurationManager.AppSettings("JwtIssuer")
                Dim audience As String = System.Configuration.ConfigurationManager.AppSettings("JwtAudience")

                Dim symmetricKey = New Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                    System.Text.Encoding.UTF8.GetBytes(secretKey))

                Dim validationParameters As New Microsoft.IdentityModel.Tokens.TokenValidationParameters With {
                    .ValidateIssuerSigningKey = True,
                    .IssuerSigningKey = symmetricKey,
                    .ValidateIssuer = True,
                    .ValidIssuer = issuer,
                    .ValidateAudience = True,
                    .ValidAudience = audience,
                    .ValidateLifetime = True,
                    .ClockSkew = TimeSpan.FromMinutes(5)
                }

                Dim handler As New System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler()
                Dim securityToken As Microsoft.IdentityModel.Tokens.SecurityToken = Nothing
                Dim principal As System.Security.Claims.ClaimsPrincipal =
                    handler.ValidateToken(tokenString, validationParameters, securityToken)

                HttpContext.Current.User = principal
                System.Threading.Thread.CurrentPrincipal = principal
            Catch
                ' Token inválido o expirado: se ignora aquí.
                ' JwtAuthorizeAttribute rechaza la solicitud con 401.
            End Try
        End If
    End Sub

</script>