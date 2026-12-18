-- 00-setup.sql
CREATE DATABASE IsolationDemo;
GO
USE IsolationDemo;
GO

CREATE TABLE Products
(
    Id       INT           NOT NULL PRIMARY KEY,
    Name     NVARCHAR(50)  NOT NULL,
    Category NVARCHAR(50)  NOT NULL,
    Price    DECIMAL(10,2) NOT NULL
);
GO

INSERT INTO Products (Id, Name, Category, Price) VALUES
(1, 'Pen',      'Stationery', 100),
(2, 'Notebook', 'Books',      200),
(3, 'Novel',    'Books',      300);
GO

-- Check: READ_COMMITTED_SNAPSHOT must be OFF (0) for this demo
SELECT name, is_read_committed_snapshot_on
FROM sys.databases
WHERE name = 'IsolationDemo';