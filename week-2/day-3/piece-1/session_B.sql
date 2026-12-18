
USE IsolationDemo;

-- 1. DIRTY READ

-- ---------- Run 1: READ UNCOMMITTED (shows the problem) ----------

-- Step 2 (Session B)
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- >>> Now go to Session A, Step 3

-- Step 4 (Session B): read the price
SELECT Id, Price FROM Products WHERE Id = 1;
-- Result: 999 returned immediately (uncommitted value) -> DIRTY READ

-- >>> Now go to Session A, Step 5

-- Step 6 (Session B): read again
SELECT Id, Price FROM Products WHERE Id = 1;
-- Result: 100 -> the 999 read in Step 4 never really existed


-- ---------- Run 2: READ COMMITTED (dirty read prevented) ----------

-- Step 2 (Session B)
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;

-- >>> Now go to Session A, Step 3

-- Step 4 (Session B): read the price
SELECT Id, Price FROM Products WHERE Id = 1;
-- Result: query WAITS (blocked by Session A's uncommitted change). Do not cancel.

-- >>> Now go to Session A, Step 5

-- Step 6 (Session B): just look, do not run anything
-- Result: Step 4 finished by itself and returned 100 -> B never saw 999 -> dirty read prevented


-- =====================================================================
-- 2. NON-REPEATABLE READ
-- =====================================================================

-- ---------- Run 1: READ COMMITTED (shows the problem) ----------

-- Step 2 (Session B): start transaction, first read
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
BEGIN TRAN;
SELECT Id, Price FROM Products WHERE Id = 2;
-- Result: 200

-- >>> Now go to Session A, Step 3

-- Step 4 (Session B): second read in the same transaction
SELECT Id, Price FROM Products WHERE Id = 2;
-- Result: 250 -> same row, different value -> NON-REPEATABLE READ

-- Step 5 (Session B)
COMMIT;


-- ---------- Run 2: REPEATABLE READ (non-repeatable read prevented) ----------

-- Step 2 (Session B): start transaction, first read
SET TRANSACTION ISOLATION LEVEL REPEATABLE READ;
BEGIN TRAN;
SELECT Id, Price FROM Products WHERE Id = 2;
-- Result: 200

-- >>> Now go to Session A, Step 3 (it will wait)

-- Step 4 (Session B): second read in the same transaction
SELECT Id, Price FROM Products WHERE Id = 2;
-- Result: 200 -> same value both times -> non-repeatable read prevented

-- Step 5 (Session B): finish, this releases the lock
COMMIT;

-- >>> Now go to Session A, Step 6 (its UPDATE finishes by itself)


-- =====================================================================
-- 3. PHANTOM READ
-- =====================================================================

-- ---------- Run 1: REPEATABLE READ (shows the problem) ----------

-- Step 2 (Session B): start transaction, first read
SET TRANSACTION ISOLATION LEVEL REPEATABLE READ;
BEGIN TRAN;
SELECT * FROM Products WHERE Category = 'Books';
-- Result: 2 rows (Notebook, Novel)

-- >>> Now go to Session A, Step 3

-- Step 4 (Session B): second read in the same transaction
SELECT * FROM Products WHERE Category = 'Books';
-- Result: 3 rows (Comic appeared) -> PHANTOM READ

-- Step 5 (Session B)
COMMIT;


-- ---------- Run 2: SERIALIZABLE (phantom read prevented) ----------

-- Step 2 (Session B): start transaction, first read
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRAN;
SELECT * FROM Products WHERE Category = 'Books';
-- Result: 2 rows

-- >>> Now go to Session A, Step 3 (it will wait)

-- Step 4 (Session B): second read in the same transaction
SELECT * FROM Products WHERE Category = 'Books';
-- Result: 2 rows -> no new row -> phantom read prevented

-- Step 5 (Session B): finish, this releases the range lock
COMMIT;

-- >>> Now go to Session A, Step 6 (its INSERT finishes by itself)