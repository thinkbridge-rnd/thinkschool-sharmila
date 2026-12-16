--  Session B

--step 3 (Locks Row 2)
USE IsolationDemo;
BEGIN TRAN;
UPDATE Products SET Price = 222 WHERE Id = 2;

--step 5 (Session B asks for Row 1 , deadlock here)
UPDATE Products SET Price = 222 WHERE Id = 1;


-- Fix with consistent lock ordering 

-- Step 3
-- Session B Starts with Row1
BEGIN TRAN;
UPDATE Products SET Price = 222 WHERE Id = 1;

--Step 5 - Session B finished by itself after step4 Commit on Session A(

--Step 6  session B takes row 2 and finishes  

UPDATE Products SET Price = 222 WHERE Id = 2;
COMMIT;