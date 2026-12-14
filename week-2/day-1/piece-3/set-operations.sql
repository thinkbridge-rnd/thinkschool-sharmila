/*
  Week 2 - Day 7: Set operations (UNION / INTERSECT / EXCEPT)
  Database: the QuotesApi SQL Server database (connection string in user-secrets: ConnectionStrings:Quotes).
  Tables used: Quotes, Collections, CollectionItem (real tables)
               #Tags, #QuoteTags (temporary tables created by this script, see "Setup" below).

  The task gives business questions, not SQL. Each query below starts with the question,
  then how it is translated into SQL.

  What a set operation is:
  It takes the result of two SELECTs and combines them ROW BY ROW (a JOIN combines
  COLUMN BY COLUMN instead).

    A UNION     B  -> rows that are in A or in B (or both).      Duplicates removed.
    A UNION ALL B  -> every row of A followed by every row of B. Duplicates KEPT (faster).
    A INTERSECT B  -> rows that are in A AND in B.               Duplicates removed.
    A EXCEPT    B  -> rows that are in A but NOT in B.           Duplicates removed.

  Rules:
    - Both SELECTs must return the same number of columns, with compatible types.
    - The column names of the result come from the FIRST SELECT.
    - ORDER BY can only be written once, at the very end (it sorts the final result).
    - Unlike "=", set operations treat two NULLs as equal.
    - Order matters for EXCEPT: A EXCEPT B is not the same as B EXCEPT A.

  Why the temporary tables:
  The QuotesApi schema has no tags, and no 'classic' / 'modern' sets of authors.
    - Tags: #Tags (Id, Name, Category) and #QuoteTags (QuoteId, TagId) are created below.
      A tag belongs to one category, and a quote can have many tags.
    - 'classic' and 'modern': these are two Collections with those names.
      An author is "in the classic set" when one of their quotes is in the 'classic' collection.

  HOW TO RUN: select the WHOLE file and run it at once (F5).
  Everything happens inside one transaction and the last line is ROLLBACK, so nothing is
  saved: the demo quotes and collections are removed again, and the temporary tables are dropped.

  Note: EF Core adds "IsDeleted = 0" to every LINQ query automatically (HasQueryFilter),
  but raw SQL does not get that filter, so every query below adds it by hand.
*/

BEGIN TRANSACTION;


/* ------------------------------------------------------------------------------------
   SETUP: temporary tag tables + demo data
   ------------------------------------------------------------------------------------ */

-- A table name starting with # is a temporary table: it exists only in this connection.
CREATE TABLE #Tags (
    Id       INT IDENTITY(1, 1) PRIMARY KEY,
    Name     NVARCHAR(50) NOT NULL,
    Category NVARCHAR(50) NOT NULL
);

CREATE TABLE #QuoteTags (
    QuoteId INT NOT NULL,
    TagId   INT NOT NULL,
    PRIMARY KEY (QuoteId, TagId)        -- the same tag cannot be added to a quote twice
);

-- Demo quotes. Every demo author starts with "Demo" so they are easy to spot in the results.
INSERT INTO Quotes (Author, Text, IsDeleted, CreatedAt, OwnerId) VALUES
    ('Demo Seneca',  'Demo: Luck is what happens when preparation meets opportunity.', 0, SYSUTCDATETIME(), 'local:1'),
    ('Demo Seneca',  'Demo: We suffer more in imagination than in reality.',           0, SYSUTCDATETIME(), 'local:1'),
    ('Demo Twain',   'Demo: The secret of getting ahead is getting started.',          0, SYSUTCDATETIME(), 'local:1'),
    ('Demo Twain',   'Demo: Get your facts first, then distort them as you please.',   0, SYSUTCDATETIME(), 'local:1'),
    ('Demo Angelou', 'Demo: Nothing will work unless you do.',                         0, SYSUTCDATETIME(), 'local:1'),
    ('Demo Jobs',    'Demo: Stay hungry, stay foolish.',                               0, SYSUTCDATETIME(), 'local:1'),
    ('Demo Rumi',    'Demo: What you seek is seeking you.',                            0, SYSUTCDATETIME(), 'local:1'),
    ('Demo Deleted', 'Demo: This quote is soft-deleted.',                              1, SYSUTCDATETIME(), 'local:1');

-- Tags in two categories. "life" exists in BOTH categories (on purpose, see query 3).
INSERT INTO #Tags (Name, Category) VALUES
    ('wisdom',     'philosophy'),
    ('life',       'philosophy'),
    ('mind',       'philosophy'),
    ('success',    'motivation'),
    ('life',       'motivation'),
    ('action',     'motivation'),
    ('technology', 'business');      -- third category: must NOT appear in query 3

-- Tag some of the demo quotes (looked up by their Text and the tag's Name + Category).
-- Demo Angelou, Demo Rumi and Demo Deleted get NO tags.
-- Demo Twain gets a tag on only ONE of the two quotes.
INSERT INTO #QuoteTags (QuoteId, TagId)
SELECT q.Id, t.Id
FROM (VALUES
        ('Demo: Luck is what happens when preparation meets opportunity.', 'success',    'motivation'),
        ('Demo: We suffer more in imagination than in reality.',           'mind',       'philosophy'),
        ('Demo: We suffer more in imagination than in reality.',           'life',       'philosophy'),
        ('Demo: The secret of getting ahead is getting started.',          'action',     'motivation'),
        ('Demo: Stay hungry, stay foolish.',                               'technology', 'business')
     ) AS v (QuoteText, TagName, TagCategory)
JOIN Quotes q ON q.Text = v.QuoteText
JOIN #Tags  t ON t.Name = v.TagName AND t.Category = v.TagCategory;

-- The two collections that are the 'classic' and 'modern' sets.
INSERT INTO Collections (Name, OwnerId) VALUES
    ('classic', 'local:1'),
    ('modern',  'local:1');

-- classic: Seneca, Twain, Rumi       modern: Twain, Jobs, Rumi, Angelou
INSERT INTO CollectionItem (CollectionId, QuoteId, AddedAt)
SELECT c.Id, q.Id, SYSUTCDATETIME()
FROM (VALUES
        ('classic', 'Demo: Luck is what happens when preparation meets opportunity.'),
        ('classic', 'Demo: Get your facts first, then distort them as you please.'),
        ('classic', 'Demo: What you seek is seeking you.'),
        ('modern',  'Demo: The secret of getting ahead is getting started.'),
        ('modern',  'Demo: Stay hungry, stay foolish.'),
        ('modern',  'Demo: What you seek is seeking you.'),
        ('modern',  'Demo: Nothing will work unless you do.')
     ) AS v (CollectionName, QuoteText)
JOIN Collections c ON c.Name = v.CollectionName
JOIN Quotes q      ON q.Text = v.QuoteText;


/* ------------------------------------------------------------------------------------
   1. Question: "Which authors have quotes, but no tags?"

   Translation:
     all authors that have a quote          (set A)
     EXCEPT
     authors that have a tagged quote       (set B)
   -> authors in A that are not in B.

   Meaning of "no tags": NONE of the author's quotes has a tag.
   EXCEPT works on the author name, so an author with one tagged and one untagged quote
   (Demo Twain) is in set B and is removed.
   Soft-deleted quotes are ignored on both sides, so Demo Deleted is not "an author with quotes".

   Expected demo authors: Demo Angelou, Demo Rumi.
   Real authors from your database also appear, because none of them has a tag.
   ------------------------------------------------------------------------------------ */
SELECT q.Author
FROM Quotes q
WHERE q.IsDeleted = 0

EXCEPT

SELECT q.Author
FROM Quotes q
JOIN #QuoteTags qt ON qt.QuoteId = q.Id
WHERE q.IsDeleted = 0

ORDER BY Author;

/* Same answer without EXCEPT (for comparison):
SELECT DISTINCT q.Author
FROM Quotes q
WHERE q.IsDeleted = 0
  AND NOT EXISTS (SELECT 1
                  FROM Quotes q2
                  JOIN #QuoteTags qt ON qt.QuoteId = q2.Id
                  WHERE q2.Author = q.Author AND q2.IsDeleted = 0)
ORDER BY q.Author;
   EXCEPT is shorter and removes duplicates by itself (no DISTINCT needed).
   NOT EXISTS is needed when more columns must be returned than the ones being compared.
*/


/* ------------------------------------------------------------------------------------
   2. Question: "Which authors are in both the 'classic' and the 'modern' sets?"

   Translation:
     authors with a quote in the 'classic' collection     (set A)
     INTERSECT
     authors with a quote in the 'modern' collection      (set B)
   -> authors that are in A and in B.

   Note: the author only needs to be in both sets, not with the same quote.
   Demo Twain has one quote in classic and a DIFFERENT quote in modern -> included.
   Demo Rumi has the same quote in both -> included.

   Expected: Demo Rumi, Demo Twain.

   Why not just "WHERE c.Name = 'classic' AND c.Name = 'modern'":
   one row has only one collection name, so that WHERE is never true and returns nothing.
   ------------------------------------------------------------------------------------ */
SELECT q.Author
FROM Quotes q
JOIN CollectionItem ci ON ci.QuoteId = q.Id
JOIN Collections c     ON c.Id = ci.CollectionId
WHERE c.Name = 'classic' AND q.IsDeleted = 0

INTERSECT

SELECT q.Author
FROM Quotes q
JOIN CollectionItem ci ON ci.QuoteId = q.Id
JOIN Collections c     ON c.Id = ci.CollectionId
WHERE c.Name = 'modern' AND q.IsDeleted = 0

ORDER BY Author;


/* ------------------------------------------------------------------------------------
   3. Question: "Give one combined list of the distinct tags in two categories."
      (here: 'philosophy' and 'motivation')

   Translation:
     tag names in 'philosophy'    (set A)
     UNION
     tag names in 'motivation'    (set B)
   -> every tag name from A or B, each name only once.

   "life" is in both categories. UNION shows it once (distinct).
   "technology" is in the 'business' category, so it is not in the list.

   Expected: action, life, mind, success, wisdom (5 rows).
   ------------------------------------------------------------------------------------ */
SELECT t.Name AS TagName
FROM #Tags t
WHERE t.Category = 'philosophy'

UNION

SELECT t.Name
FROM #Tags t
WHERE t.Category = 'motivation'

ORDER BY TagName;

-- 3b. The same with UNION ALL, to see the difference: "life" now appears twice (6 rows).
SELECT t.Name AS TagName
FROM #Tags t
WHERE t.Category = 'philosophy'

UNION ALL

SELECT t.Name
FROM #Tags t
WHERE t.Category = 'motivation'

ORDER BY TagName;


ROLLBACK TRANSACTION;   -- removes the demo quotes, collections and temporary tables; nothing is saved
