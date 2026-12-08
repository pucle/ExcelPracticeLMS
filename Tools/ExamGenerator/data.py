import random
NAMES = ["An", "Binh", "Chi", "Dung", "Giang", "Hoa", "Khanh", "Lan", "Minh", "Nga", "Phuc", "Quang", "Son", "Thao", "Trang", "Tuan", "Uyen", "Vinh", "Xuan", "Yen"]
REGIONS = ["West", "East", "North", "South", "Central"]
CITIES = ["Hanoi", "Hue", "Danang", "Saigon", "Cantho", "Haiphong"]
PRODUCTS = ["Laptop", "Monitor", "Keyboard", "Mouse", "Printer", "Webcam", "Headset", "Tablet"]
FRUITS = ["Apple", "Banana", "Cherry", "Grape", "Mango", "Orange", "Peach", "Pear"]
DEPTS = ["Sales", "HR", "IT", "Finance", "Marketing"]
MONTHS = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"]
DAYS = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"]

def rnd(seed): return random.Random(seed)

def sales_rows(r, n, pool=PRODUCTS):
    prods = r.sample(pool, n)
    return [[p, r.choice([5, 8, 10, 12, 15, 20, 25, 30, 40]), r.choice([12, 18, 25, 40, 55, 75, 120, 150, 299])] for p in prods]

def quarters_rows(r, names, lo=20, hi=95):
    return [[n, r.randint(lo, hi), r.randint(lo, hi), r.randint(lo, hi), r.randint(lo, hi)] for n in names]

def grades_rows(r, names):
    return [[n, r.randint(40, 100), r.randint(40, 100), r.randint(40, 100)] for n in names]

def emp_rows(r, names):
    return [[n, r.choice(DEPTS), r.choice([900, 1100, 1250, 1400, 1650, 1800, 2200, 2600])] for n in names]
