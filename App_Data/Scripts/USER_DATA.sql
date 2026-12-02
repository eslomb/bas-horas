-- Datos adicionales de cada usuario: reemplaza a las profile properties de ASP.NET Membership
-- (Legajo, Modalidad, Centro, CUIL, PeriodoAbierto, Dependencia), que vivian serializadas en
-- aspnet_Profile.PropertyValuesString y solo se podian leer de a un usuario a la vez.
-- Usada por la API (/api/usuarios, /api/costos, /api/reportes) y por el SP spReporteGeneral.
-- La carga inicial desde aspnet_Profile la hace USER_DATA_MIGRAR.sql.
-- Idempotente: no hace nada si la tabla ya existe.
--
-- La clave es UserName y no UserId: todo el codigo trabaja con usernames y el SP une contra
-- REGISTROS.Usuario, asi que un uniqueidentifier obligaria a un JOIN extra a aspnet_Users en
-- cada consulta. Membership no permite renombrar usuarios, asi que la clave es estable.
-- Sin FK a aspnet_Users: el resto del esquema tampoco la tiene (REGISTROS.Usuario y
-- REMUNERACIONES.Usuario son strings sueltos) y ataria el borrado de usuarios del provider.
IF OBJECT_ID('dbo.USER_DATA', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.USER_DATA (
        UserName       nvarchar(256) NOT NULL,
        Legajo         nvarchar(50)  NULL,
        -- Jornada en horas. Se expone como Modalidad en /api/usuarios y como Jornada en los reportes.
        Modalidad      decimal(5, 2) NOT NULL CONSTRAINT DF_USER_DATA_Modalidad DEFAULT (0),
        -- Mismo tipo que CENTROS.CodCen, con el que se compara (no hay FK, igual que en el resto).
        Centro         varchar(50)   NULL,
        CUIL           nvarchar(20)  NULL,
        -- Dias hacia atras que el usuario puede editar. Default 30: el mismo que tenia en Web.config.
        PeriodoAbierto smallint      NOT NULL CONSTRAINT DF_USER_DATA_PeriodoAbierto DEFAULT (30),
        -- Legajo del superior: define el "equipo" (/api/usuarios/equipo y el alcance de un Avanzado).
        Dependencia    nvarchar(50)  NULL,
        CONSTRAINT PK_USER_DATA PRIMARY KEY CLUSTERED (UserName)
    );

    -- Resolver el equipo de un usuario: antes era un escaneo del Profile de todos los usuarios.
    CREATE INDEX IX_USER_DATA_Dependencia ON dbo.USER_DATA (Dependencia) INCLUDE (UserName);

    -- Baja de un centro (409 si esta en uso) y el filtro DeCentro de los reportes.
    CREATE INDEX IX_USER_DATA_Centro ON dbo.USER_DATA (Centro);

    -- Legajo de cada usuario en remuneraciones, y el otro lado del match de equipo.
    CREATE INDEX IX_USER_DATA_Legajo ON dbo.USER_DATA (Legajo);
END
