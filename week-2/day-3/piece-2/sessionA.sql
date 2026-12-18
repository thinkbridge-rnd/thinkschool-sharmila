--Session A

--step 1 reset data
USE IsolationDemo;
UPDATE Products SET Price = 100 WHERE Id = 1;
UPDATE Products SET Price = 200 WHERE Id = 2;
SELECT * FROM Products;

--step 2 Session A locks Row 1
BEGIN TRAN;
UPDATE Products SET Price = 111 WHERE Id = 1;

--step 4 Session A asks for Row 2 

UPDATE Products SET Price = 111 WHERE Id = 2; -- Result : Executing query

COMMIT;

-- Fix with consistent lock ordering 

--Step 1
UPDATE Products SET Price = 100 WHERE Id = 1;
UPDATE Products SET Price = 200 WHERE Id = 2;
SELECT * FROM Products;

--Step2 (Session A locks Row 1)

BEGIN TRAN;
UPDATE Products SET Price = 111 WHERE Id = 1;

--Step 4- Session A takes row 2 and finich
UPDATE Products SET Price = 111 WHERE Id = 2;
COMMIT;
