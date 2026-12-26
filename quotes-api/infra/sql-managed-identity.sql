-- Gives the API's Managed Identity access to the "quotes" database. Run it once, in the database
-- "quotes" (not "master"), signed in as the Microsoft Entra admin of the SQL server.
--
-- id-cbqpdjthkb5ga is the name of the identity (azd env get-value API_IDENTITY_NAME).
-- It gets rights in this database only. The SQL admin login had rights on the whole server.

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'id-cbqpdjthkb5ga')
    CREATE USER [id-cbqpdjthkb5ga] FROM EXTERNAL PROVIDER;

-- Read and write the rows.
ALTER ROLE db_datareader ADD MEMBER [id-cbqpdjthkb5ga];
ALTER ROLE db_datawriter ADD MEMBER [id-cbqpdjthkb5ga];

-- Create and change tables: the API runs its EF Core migrations when it starts.
ALTER ROLE db_ddladmin ADD MEMBER [id-cbqpdjthkb5ga];

-- Check: this must show the user with three roles.
SELECT u.name AS UserName, r.name AS RoleName
FROM sys.database_role_members AS m
JOIN sys.database_principals AS u ON u.principal_id = m.member_principal_id
JOIN sys.database_principals AS r ON r.principal_id = m.role_principal_id
WHERE u.name = N'id-cbqpdjthkb5ga';
