/* =============================================================
   Clustered vs Non-Clustered Indexes - practice script
   Runs in a NEW database (IndexDemo). Does not touch any other DB.
   How to run: select (highlight) ONE step at a time and press F5.
   Before running: press Ctrl+M to turn on "Actual Execution Plan".
   ============================================================= */

/* ---------- STEP 1: Create a separate practice database ---------- */
CREATE DATABASE IndexDemo;
GO
USE IndexDemo;
GO

/* ---------- STEP 2: Create the table (no indexes = heap) ---------- */
CREATE TABLE dbo.Orders
(
    OrderId     INT           NOT NULL,
    CustomerId  INT           NOT NULL,
    OrderDate   DATE          NOT NULL,
    Amount      DECIMAL(10,2) NOT NULL,
    Status      VARCHAR(20)   NOT NULL
);
GO

/* ---------- STEP 3: Generate 100,000 rows ---------- */
WITH Numbers AS
(
    SELECT TOP (100000)
        ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects a
    CROSS JOIN sys.all_objects b
)
INSERT INTO dbo.Orders (OrderId, CustomerId, OrderDate, Amount, Status)
SELECT
    n,
    ABS(CHECKSUM(NEWID())) % 5000 + 1,
    DATEADD(DAY, -(ABS(CHECKSUM(NEWID())) % 1095), '2026-12-01'),
    CAST(ABS(CHECKSUM(NEWID())) % 100000 / 100.0 AS DECIMAL(10,2)),
    CHOOSE(n % 4 + 1, 'Pending', 'Shipped', 'Delivered', 'Cancelled')  -- based on n, never NULL
FROM Numbers;
GO

SELECT COUNT(*) AS TotalRows FROM dbo.Orders;   -- expect 100000
GO

/* ---------- STEP 4: Turn on measurement ---------- */
USE IndexDemo;
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
GO

/* ---------- STEP 5: BASELINE - run all 3 queries with NO indexes ----------
   Write down "logical reads" from the Messages tab for each query. */

-- Q1
SELECT * FROM dbo.Orders WHERE OrderId BETWEEN 1000 AND 1100;

-- Q2
SELECT OrderId, CustomerId FROM dbo.Orders WHERE CustomerId = 42;

-- Q3
SELECT SUM(Amount) FROM dbo.Orders
WHERE OrderDate BETWEEN '2026-01-01' AND '2026-01-31';
GO

/* ---------- STEP 6: WRITE TEST on the heap (no indexes) ----------
   Write down logical reads + elapsed time of the INSERT. */
INSERT INTO dbo.Orders (OrderId, CustomerId, OrderDate, Amount, Status)
SELECT TOP (10000)
    100000 + ROW_NUMBER() OVER (ORDER BY (SELECT NULL)),
    ABS(CHECKSUM(NEWID())) % 5000 + 1,
    '2026-12-10', 100.00, 'Pending'
FROM sys.all_objects a
CROSS JOIN sys.all_objects b;

-- Remove the test rows again
DELETE FROM dbo.Orders WHERE OrderId > 100000;
GO

/* ---------- STEP 7: Clustered index, then re-run Q1 ---------- */
CREATE CLUSTERED INDEX CIX_Orders_OrderId ON dbo.Orders (OrderId);
GO
SELECT * FROM dbo.Orders WHERE OrderId BETWEEN 1000 AND 1100;
GO

/* ---------- STEP 8: Non-clustered index #1, then re-run Q2 ---------- */
CREATE NONCLUSTERED INDEX IX_Orders_CustomerId ON dbo.Orders (CustomerId);
GO
SELECT OrderId, CustomerId FROM dbo.Orders WHERE CustomerId = 42;
GO

/* ---------- STEP 9: Non-clustered index #2 (covering), then re-run Q3 ---------- */
CREATE NONCLUSTERED INDEX IX_Orders_OrderDate ON dbo.Orders (OrderDate) INCLUDE (Amount);
GO
SELECT SUM(Amount) FROM dbo.Orders
WHERE OrderDate BETWEEN '2026-01-01' AND '2026-01-31';
GO

/* ---------- STEP 10: WRITE TEST again (now with 3 indexes) ----------
   Compare logical reads + elapsed time with STEP 6. */
INSERT INTO dbo.Orders (OrderId, CustomerId, OrderDate, Amount, Status)
SELECT TOP (10000)
    100000 + ROW_NUMBER() OVER (ORDER BY (SELECT NULL)),
    ABS(CHECKSUM(NEWID())) % 5000 + 1,
    '2026-12-10', 100.00, 'Pending'
FROM sys.all_objects a
CROSS JOIN sys.all_objects b;

DELETE FROM dbo.Orders WHERE OrderId > 100000;
GO

/* ---------- OPTIONAL: delete the practice database after submission ----------
USE master;
GO
DROP DATABASE IndexDemo;
GO
*/
