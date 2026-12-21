# Add a sample book, its author and genre.
# Set LIBRARY_DB_CONNECTION to a PostgreSQL connection for the database.

INSERT INTO genres (name)
VALUES ('Детектив')
ON CONFLICT (name) DO NOTHING;

INSERT INTO authors (name)
VALUES ('Анна Примерова')
ON CONFLICT (name) DO NOTHING;

INSERT INTO books (isbn, title, published_year, total_copies, genre_id)
SELECT '9785000000001', 'Тайна старого маяка', 2024, 3, g.id
FROM genres AS g
WHERE g.name = 'Детектив'
ON CONFLICT (isbn) DO NOTHING;

INSERT INTO book_authors (book_id, author_id)
SELECT b.id, a.id
FROM books AS b
CROSS JOIN authors AS a
WHERE b.isbn = '9785000000001' AND a.name = 'Анна Примерова'
ON CONFLICT (book_id, author_id) DO NOTHING;

INSERT INTO readers (first_name, last_name, email, phone)
VALUES ('Иван', 'Иванов', 'ivan@example.local', '+7 900 000-00-00');
