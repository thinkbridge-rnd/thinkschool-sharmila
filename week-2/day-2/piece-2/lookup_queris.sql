/* ---------- STEP 1: Use the practice database, turn on measurement ---------- */
SET STATISTICS IO ON;

/* ---------- STEP 2: BEFORE - query that causes a Key Lookup ----------
   IX_Orders_CustomerId has only CustomerId (+ OrderId, the clustered key).
   OrderDate, Amount and Status are not in it, so for each of the 28 rows
   SQL Server goes back to the clustered index to get them (Key Lookup). */
SELECT OrderId, CustomerId, OrderDate, Amount, Status
FROM dbo.Orders
WHERE CustomerId = 42;

/* ---------- STEP 3: Covering index ----------
   CustomerId is the key (used to search).
   OrderDate, Amount and Status are INCLUDEd: stored only in the leaf level,
   so the query gets every column it needs from the index itself. */

CREATE NONCLUSTERED INDEX IX_Orders_CustomerId_Covering
ON dbo.Orders (CustomerId)
INCLUDE (OrderDate, Amount, Status);

/* ---------- STEP 4: AFTER - same query, Key Lookup is gone ---------- */