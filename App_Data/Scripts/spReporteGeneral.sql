-- Reporte general de registros de horas por usuario y rango de fechas.
-- Usado por la API: GET /api/reportes/{id}/registros y /exportar (via IReporteGeneralRepository).
-- Idempotente: crea el SP si no existe y despues lo reemplaza, asi que se puede correr siempre.
--
-- CAMBIO 2026-12: LEGAJO, JORNADA, CENTRO y CUIL salian hardcodeados en NULL ("valores a averiguar
-- por Membership") y la API los completaba leyendo el perfil de cada usuario, uno por uno. Ahora
-- salen de la tabla USER_DATA con un JOIN. Antes de correr esto hace falta USER_DATA.sql y
-- USER_DATA_MIGRAR.sql, y hay que actualizar el complex type spReporteGeneral_Result del EDMX
-- (esas cuatro columnas estaban tipadas como Int32 justamente porque siempre venian en NULL).
--
-- OJO con los alias de las columnas: el mapeo del EDMX los toma literales. En particular
-- [FECHA_ACTIVIDAD] va con guion bajo; con un espacio EF falla con "The data reader is
-- incompatible with the specified 'BASHorasModel.spReporteGeneral_Result'".
IF OBJECT_ID('dbo.spReporteGeneral', 'P') IS NULL
    EXEC('CREATE PROC dbo.spReporteGeneral AS SELECT 1');
GO

ALTER Proc [dbo].[spReporteGeneral]
 -- StoredProc general por usuario y que busca entre fechas 
	@Desde date = null,
	@Hasta date = null,
	@Usuario nvarchar(256) = null,
	@IdProd int = 0,
	@IdAct int = 0,
	@CodPais nchar(2) = null
AS
BEGIN
	set nocount on
	SET XACT_ABORT ON	
	
	SELECT 
		reg.IDReg,		
		reg.Fecha as [FECHA_ACTIVIDAD], 
		LTRIM(RTRIM( reg.Usuario)) as [USUARIO] ,
		act.Codigo as [COD_ACTIVIDAD], 
		act.Actividad as [ACTIVIDAD],
		reg.CodPais as [PAIS],
		prod.IDPro as [ID_PRODUCTO],
		prod.Producto as [PRODUCTO],
		reg.Horas as [HORAS],
		reg.Minutos as [MINUTOS],
		reg.Observaciones as [OBSERVACIONES],
		rem.Remuneracion AS [REMUNERACION],
		-- Datos del usuario (antes NULL, se completaban desde el Profile de Membership).
		-- Van con ISNULL para devolver lo mismo que daba el Profile cuando el dato faltaba:
		-- cadena vacia en los textos y 0 en la jornada (sus defaultValue de Web.config).
		ISNULL(ud.Legajo, '')    AS [LEGAJO], 
		ISNULL(ud.Modalidad, 0)  AS [JORNADA],
		ISNULL(ud.Centro, '')    AS [CENTRO],
		ISNULL(ud.CUIL, '')      AS [CUIL]
	FROM [REGISTROS] reg WITH (NOLOCK)  
		left join ACTIVIDADES act WITH (NOLOCK)  on reg.idActividad=act.IDAct
		left join PRODUCTOS prod WITH (NOLOCK)  on reg.idProducto=prod.IDPro 
		left join PAISES pai WITH (NOLOCK) on reg.CodPais = pai.Codigo
		LEFT JOIN REMUNERACIONES rem WITH (NOLOCK) 
			ON rem.Usuario = reg.Usuario
		   AND rem.Mes = MONTH(reg.Fecha)
		   AND rem.Anio = YEAR(reg.Fecha)
		-- USER_DATA.UserName esta normalizado sin espacios al borde; REGISTROS.Usuario no.
		LEFT JOIN USER_DATA ud WITH (NOLOCK)
			ON ud.UserName = LTRIM(RTRIM(reg.Usuario))
	WHERE 
		1=1 and 
		(reg.Horas + reg.Minutos > 0) and
		(reg.Usuario=@Usuario or @Usuario is null) and
		(reg.idProducto = @IdProd or @IdProd = 0) and
		(reg.idActividad = @IdAct or @IdAct = 0) and
		(reg.CodPais = @CodPais or @CodPais is null) and
		(reg.Fecha >= @Desde or @Desde is null) and 
		(Fecha <= @Hasta or @Hasta is null)
	order by reg.fecha desc, reg.Usuario
END
