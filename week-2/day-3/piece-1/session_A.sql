-- =====================================================================
-- SESSION A  (Isolation levels + read anomalies)

-- setup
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


SELECT name, is_read_committed_snapshot_on
FROM sys.databases
WHERE name = 'IsolationDemo';



-- 1. DIRTY READ

-- Run 1: Session B uses READ UNCOMMITTED (shows the problem)

-- Step 1 (Session A): reset
USE IsolationDemo;
UPDATE Products SET Price = 100 WHERE Id = 1;
SELECT * FROM Products;
-- Result: Pen price = 100

-- Session B, Step 2

-- Step 3 (Session A): change the price, do NOT commit
BEGIN TRAN;
UPDATE Products SET Price = 999 WHERE Id = 1;
-- Result: 1 row affected (not saved yet)

-- >>> Session B, Step 4

-- Step 5 (Session A): cancel the change
ROLLBACK;
-- Result: 999 is thrown away

-- >>> Session B, Step 6


-- Run 2: Session B uses READ COMMITTED (dirty read prevented) ----------

-- Step 1 (Session A): reset
UPDATE Products SET Price = 100 WHERE Id = 1;
SELECT * FROM Products;
-- Result: Pen price = 100

-- Session B, Step 2

-- Step 3 (Session A): change the price, do NOT commit
BEGIN TRAN;
UPDATE Products SET Price = 999 WHERE Id = 1;
-- Result: 1 row affected (not saved yet)

-- Session B, Step 4 (it will wait)

-- Step 5 (Session A): cancel the change
ROLLBACK;

-- Session B, Step 6 (just look, Step 4 finishes by itself)


-- =====================================================================
-- 2. NON-REPEATABLE READ
-- =====================================================================

-- ---------- Run 1: Session B uses READ COMMITTED (shows the problem) ----------

-- Step 1 (Session A): reset
UPDATE Products SET Price = 200 WHERE Id = 2;
SELECT * FROM Products;
-- Result: Notebook price = 200

-- Session B, Step 2

-- Step 3 (Session A): update and save (autocommit)
UPDATE Products SET Price = 250 WHERE Id = 2;
-- Result: 1 row affected immediately (no waiting)

-- Session B, Step 4


-- ---------- Run 2: Session B uses REPEATABLE READ (non-repeatable read prevented) ----------

-- Step 1 (Session A): reset
UPDATE Products SET Price = 200 WHERE Id = 2;
SELECT * FROM Products;
-- Result: Notebook price = 200

-- >>> Now go to Session B, Step 2

-- Step 3 (Session A): try to update
UPDATE Products SET Price = 250 WHERE Id = 2;
-- Result: query WAITS (blocked by Session B's read lock). Do not cancel.

-- >>> Now go to Session B, Step 4

-- Step 6 (Session A): just look, do not run anything
-- Result: after Session B commits, the UPDATE above finishes by itself: 1 row affected


-- =====================================================================
-- 3. PHANTOM READ
-- =====================================================================

-- ---------- Run 1: Session B uses REPEATABLE READ (shows the problem) ----------

-- Step 1 (Session A): reset
DELETE FROM Products WHERE Id > 3;
SELECT * FROM Products;
-- Result: 3 rows (Pen, Notebook, Novel)

-- >>> Now go to Session B, Step 2

-- Step 3 (Session A): insert a new Book
INSERT INTO Products (Id, Name, Category, Price) VALUES (4, 'Comic', 'Books', 150);
-- Result: 1 row affected immediately (no waiting)

-- >>> Now go to Session B, Step 4


-- ---------- Run 2: Session B uses SERIALIZABLE (phantom read prevented) ----------

-- Step 1 (Session A): reset
DELETE FROM Products WHERE Id > 3;
SELECT * FROM Products;
-- Result: 3 rows

-- >>> Now go to Session B, Step 2

-- Step 3 (Session A): try to insert a new Book
INSERT INTO Products (Id, Name, Category, Price) VALUES (4, 'Comic', 'Books', 150);
-- Result: query WAITS (blocked by Session B's range lock). Do not cancel.

-- >>> Session B, Step 4

-- Step 6 (Session A): just look, do not run anything
-- Result: after Session B commits, the INSERT above finishes by itself: 1 row affected



-- SUMMARY: anomaly -> lowest isolation level that prevents it

-- Dirty read          -> READ COMMITTED
-- Non-repeatable read -> REPEATABLE READ
-- Phantom read        -> SERIALIZABLE
