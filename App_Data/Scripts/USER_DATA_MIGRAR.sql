-- Carga inicial de dbo.USER_DATA desde las profile properties de ASP.NET Membership.
-- Correr UNA VEZ por ambiente, despues de USER_DATA.sql y antes de desplegar la API que lee la tabla.
-- Idempotente: solo inserta los usuarios que todavia no tienen fila, asi que se puede repetir sin
-- duplicar ni pisar datos ya editados. No modifica ni borra nada de aspnet_Profile, que queda como
-- respaldo verificable de esta migracion.
--
-- COMO SE GUARDAN LOS PERFILES (formato del SqlProfileProvider)
-- aspnet_Profile tiene dos columnas ntext que hay que leer juntas:
--   PropertyNames        = 'Centro:S:0:3:Modalidad:S:3:64:Dependencia:S:67:4:Legajo:S:71:4:...'
--                          o sea 'nombre:S:<offset>:<largo>:' repetido, con offset base 0.
--   PropertyValuesString = todos los valores concatenados, sin separadores.
-- El valor de cada propiedad es entonces SUBSTRING(valores, offset + 1, largo).
-- Detalles que cubre el parseo de abajo:
--   * No todas las filas tienen las seis propiedades: una propiedad que falta en PropertyNames, o
--     que tiene largo 0 o negativo, queda NULL y toma el default de la columna.
--   * Modalidad aparece en DOS formas segun cuando se guardo: XML ('<?xml ...?><decimal>8.00</decimal>')
--     y string plano ('8'). Se resuelven las dos.
--   * Los valores vacios se guardan como NULL (no como cadena vacia) para que "sin centro" y
--     "sin dependencia" sean una sola cosa y los indices sirvan.
--   * Nivel de compatibilidad: la base corre en 100 (SQL 2008), asi que aca no se puede usar
--     TRY_CONVERT ni STRING_SPLIT. De ahi los CONVERT con guarda de patron.
--
-- QUE USUARIOS SE MIGRAN
-- Solo los que tienen cuenta real, es decir fila en aspnet_Membership. En la base hay perfiles
-- huerfanos (usuarios de aspnet_Users sin membership, con solo PeriodoAbierto guardado) que no
-- corresponden a ninguna cuenta viva; se cuentan como omitidos en el resumen final.
SET NOCOUNT ON;
-- El pivot con MAX(CASE ...) sobre propiedades ausentes avisa "Null value is eliminated by an
-- aggregate"; es esperado (una propiedad que falta es justamente NULL) y solo ensucia la salida.
SET ANSI_WARNINGS OFF;

BEGIN TRANSACTION;

WITH perfil AS (
    SELECT LTRIM(RTRIM(u.UserName))                   AS UserName,
           CAST(p.PropertyNames AS nvarchar(max))        AS pn,
           CAST(p.PropertyValuesString AS nvarchar(max)) AS pv
    FROM dbo.aspnet_Profile p
        JOIN dbo.aspnet_Users u      ON u.UserId = p.UserId
        JOIN dbo.aspnet_Membership m ON m.UserId = p.UserId
),
-- Una fila por (usuario, propiedad) con el valor ya recortado de PropertyValuesString.
campos AS (
    SELECT c.UserName,
           c.nombre,
           CASE WHEN c.lar > 0 THEN SUBSTRING(c.pv, c.ofs + 1, c.lar) END AS valor
    FROM (
        SELECT p.UserName,
               p.pv,
               pr.nombre,
               CASE WHEN t.ofsTxt NOT LIKE '%[^0-9]%' AND t.ofsTxt <> '' THEN CONVERT(int, t.ofsTxt) END AS ofs,
               CASE WHEN t.larTxt NOT LIKE '%[^0-9]%' AND t.larTxt <> '' THEN CONVERT(int, t.larTxt) END AS lar
        FROM perfil p
            CROSS JOIN (VALUES ('Centro'), ('Modalidad'), ('Dependencia'),
                               ('Legajo'), ('PeriodoAbierto'), ('CUIL')) AS pr(nombre)
            -- De 'nombre:S:<offset>:<largo>:' saca offset y largo como texto.
            CROSS APPLY (
                SELECT ofsTxt = LEFT(r.resto,   CHARINDEX(':', r.resto + ':') - 1),
                       larTxt = LEFT(r2.resto2, CHARINDEX(':', r2.resto2 + ':') - 1)
                FROM (SELECT resto = CASE WHEN CHARINDEX(pr.nombre + ':S:', p.pn) > 0
                                          THEN SUBSTRING(p.pn, CHARINDEX(pr.nombre + ':S:', p.pn) + LEN(pr.nombre) + 3, 40)
                                          ELSE '' END) r
                    CROSS APPLY (SELECT resto2 = SUBSTRING(r.resto, CHARINDEX(':', r.resto + ':') + 1, 40)) r2
            ) t
    ) c
),
-- Una fila por usuario, con las seis propiedades como columnas.
plano AS (
    SELECT UserName,
           MAX(CASE WHEN nombre = 'Centro'         THEN valor END) AS Centro,
           MAX(CASE WHEN nombre = 'Modalidad'      THEN valor END) AS Modalidad,
           MAX(CASE WHEN nombre = 'Dependencia'    THEN valor END) AS Dependencia,
           MAX(CASE WHEN nombre = 'Legajo'         THEN valor END) AS Legajo,
           MAX(CASE WHEN nombre = 'PeriodoAbierto' THEN valor END) AS PeriodoAbierto,
           MAX(CASE WHEN nombre = 'CUIL'           THEN valor END) AS CUIL
    FROM campos
    GROUP BY UserName
),
-- Valores normalizados: Modalidad desenvuelta del XML, textos trimmeados, vacios a NULL.
limpio AS (
    SELECT UserName,
           NULLIF(LTRIM(RTRIM(Centro)), '')      AS Centro,
           NULLIF(LTRIM(RTRIM(Legajo)), '')      AS Legajo,
           NULLIF(LTRIM(RTRIM(CUIL)), '')        AS CUIL,
           NULLIF(LTRIM(RTRIM(Dependencia)), '') AS Dependencia,
           LTRIM(RTRIM(CASE WHEN Modalidad LIKE '%<decimal>%'
                            THEN SUBSTRING(Modalidad, CHARINDEX('<decimal>', Modalidad) + 9,
                                           CHARINDEX('</decimal>', Modalidad) - CHARINDEX('<decimal>', Modalidad) - 9)
                            ELSE Modalidad END))  AS ModalidadTxt,
           LTRIM(RTRIM(PeriodoAbierto))           AS PeriodoAbiertoTxt
    FROM plano
)
INSERT INTO dbo.USER_DATA (UserName, Legajo, Modalidad, Centro, CUIL, PeriodoAbierto, Dependencia)
SELECT l.UserName,
       l.Legajo,
       -- Un valor que no sea numerico cae al default 0, igual que hacia el Profile con "" .
       CASE WHEN l.ModalidadTxt NOT LIKE '%[^0-9.]%' AND l.ModalidadTxt <> ''
            THEN CONVERT(decimal(5, 2), l.ModalidadTxt) ELSE 0 END,
       l.Centro,
       l.CUIL,
       -- Sin valor guardado vale el default de Web.config, que era 30.
       CASE WHEN l.PeriodoAbiertoTxt NOT LIKE '%[^0-9]%' AND l.PeriodoAbiertoTxt <> ''
            THEN CONVERT(smallint, l.PeriodoAbiertoTxt) ELSE 30 END,
       l.Dependencia
FROM limpio l
WHERE NOT EXISTS (SELECT 1 FROM dbo.USER_DATA d WHERE d.UserName = l.UserName);

PRINT 'Filas insertadas en USER_DATA: ' + CONVERT(varchar(10), @@ROWCOUNT);

COMMIT TRANSACTION;

-- Resumen para verificar la corrida.
SELECT (SELECT COUNT(*) FROM dbo.aspnet_Profile)                                       AS perfiles_en_aspnet_Profile,
       (SELECT COUNT(*) FROM dbo.aspnet_Profile p
            JOIN dbo.aspnet_Membership m ON m.UserId = p.UserId)                       AS perfiles_con_cuenta_real,
       (SELECT COUNT(*) FROM dbo.aspnet_Profile p
            LEFT JOIN dbo.aspnet_Membership m ON m.UserId = p.UserId
            WHERE m.UserId IS NULL)                                                    AS omitidos_sin_membership,
       (SELECT COUNT(*) FROM dbo.USER_DATA)                                            AS filas_en_USER_DATA;

-- Campos sin dato, para comparar contra lo que mostraba la pantalla de usuarios.
SELECT COUNT(*)                                                      AS total,
       SUM(CASE WHEN Legajo      IS NULL THEN 1 ELSE 0 END)          AS sin_legajo,
       SUM(CASE WHEN Centro      IS NULL THEN 1 ELSE 0 END)          AS sin_centro,
       SUM(CASE WHEN CUIL        IS NULL THEN 1 ELSE 0 END)          AS sin_cuil,
       SUM(CASE WHEN Dependencia IS NULL THEN 1 ELSE 0 END)          AS sin_dependencia,
       SUM(CASE WHEN Modalidad   = 0     THEN 1 ELSE 0 END)          AS modalidad_cero
FROM dbo.USER_DATA;
