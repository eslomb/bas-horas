-- Dependencia multiple: USER_DATA.Dependencia pasa de un legajo a una lista de legajos separados
-- por coma (ej. '2012,2389'). La API la normaliza al guardar (sin espacios, sin vacios ni repetidos)
-- con Utils.ListaDependencias.
-- Correr en cada ambiente ANTES de desplegar la API: con la columna en 50, una lista larga falla
-- al guardar. La API anterior sigue funcionando con la columna mas ancha.
-- Idempotente: se puede correr varias veces.
--
-- Se descarto una tabla aparte (UserName, Legajo) porque con ~150 usuarios el rendimiento es el
-- mismo. Si hiciera falta consultar dependencias desde SQL, se migra partiendo esta columna.

-- Con listas, el match de equipo deja de ser un "=" y el indice ya no sirve.
IF EXISTS (SELECT 1 FROM sys.indexes
           WHERE name = 'IX_USER_DATA_Dependencia' AND object_id = OBJECT_ID('dbo.USER_DATA'))
    DROP INDEX IX_USER_DATA_Dependencia ON dbo.USER_DATA;

-- 200 caracteres (max_length en bytes: nvarchar ocupa 2 por caracter).
IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.USER_DATA') AND name = 'Dependencia' AND max_length < 400)
    ALTER TABLE dbo.USER_DATA ALTER COLUMN Dependencia nvarchar(200) NULL;
