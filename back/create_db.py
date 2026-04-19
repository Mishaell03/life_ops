import sys

from app.db.init_db import init_db, reset_db
from app.db.seed import seed_data


if __name__ == "__main__":
    args = [arg.lower() for arg in sys.argv[1:]]

    if args == ["seed"]:
        seed_data()
    elif args == ["fresh"]:
        reset_db()
    elif args == ["fresh", "seed"]:
        reset_db()
        seed_data()
    else:
        init_db()
