import os
import random
from datetime import datetime, timedelta, timezone
import psycopg2

DATABASE_URL = os.environ["DATABASE_URL"]

def main():
    conn = psycopg2.connect(DATABASE_URL)
    cur = conn.cursor()

    cur.execute('DELETE FROM "CityIssues" WHERE "IsSynthetic" = TRUE;')
    cur.execute('DELETE FROM "Petitions" WHERE "IsSynthetic" = TRUE;')
    conn.commit()

    now = datetime.now(timezone.utc)
    issues_to_insert = []
    petitions_to_insert = []

    idx = 1

    def next_issue_code():
        nonlocal idx
        code = f"SYN-INC-{idx:04d}"
        idx += 1
        return code

    def next_pet_code():
        nonlocal idx
        code = f"SYN-PET-{idx:04d}"
        idx += 1
        return code

    cluster1_lat, cluster1_lng = 51.4982, 31.2893
    cluster1_texts = [
        "Відвалюється штукатурка з фасаду закинутої будівлі, небезпечно ходити поруч",
        "Сиплеться цегла та фасад старого будинку, діти ходять мимо щодня",
        "Аварійний стан фасаду, на тротуар впали шматки бетону",
        "Гора сміття та будівельних відходів біля занедбаної будівлі",
        "Стихійне сміттєзвалище біля розбитого фасаду комунального приміщення",
        "Поруч із пустуючою будівлею накопичилось сміття та сморід",
        "Небезпечний фасад будівлі, потрібен ремонт або огородження",
        "Розбиті вікна та купи сміття біля нежитлової споруди",
        "Шматки фасаду падають прямо на пішохідну доріжку",
        "Приберіть сміття біля закинутої споруди та обстежте стіни",
        "Потрібна термінова прибиральниця і ремонт аварійного фасаду",
        "Зі стіни відколюється облицювання, поруч валяється сміття"
    ]
    for text in cluster1_texts:
        lat = cluster1_lat + random.uniform(-0.0006, 0.0006)
        lng = cluster1_lng + random.uniform(-0.0008, 0.0008)
        status = random.choice(["New", "InProgress", "Resolved"])
        rating = random.choice([1, 2]) if status == "Resolved" else None
        created = now - timedelta(days=random.randint(2, 45))
        resolved = created + timedelta(days=random.randint(2, 10)) if status == "Resolved" else None
        issues_to_insert.append((lat, lng, "Центр, біля комунальної будівлі", "Благоустрій", text, status, next_issue_code(), rating, True, created, resolved))

    petitions_to_insert.append((
        next_pet_code(),
        "Реконструкція та очищення аварійної будівлі в центрі",
        "Вимагаємо провести обстеження фасаду, прибрати стихійне сміття та провести реновацію або передати в оренду закинуту будівлю.",
        "Благоустрій", 100, 78, now + timedelta(days=30), "Active", cluster1_lng, cluster1_lat, True, now - timedelta(days=15)
    ))

    cluster2_lat, cluster2_lng = 51.4910, 31.2980
    cluster2_texts = [
        "Не працює вуличне освітлення біля пішохідного переходу",
        "Повна темрява на зупинці ввечері, не горять ліхтарі",
        "Зламані ліхтарі біля переходу, водії не бачать пішоходів",
        "Не світить жоден ліхтар уздовж дороги біля школи",
        "Велика яма на дорозі прямо на пішохідному переході",
        "Після дощу в ямі біля зупинки стоїть глибока калюжа",
        "Темний перехід без освітлення, дуже небезпечно ввечері",
        "Потрібно замінити лампи в ліхтарях біля зупинки транспорту",
        "Яма на асфальті біля зебри, машини різко гальмують",
        "Небезпечна ділянка біля переходу: темно і розбитий асфальт"
    ]
    for text in cluster2_texts:
        lat = cluster2_lat + random.uniform(-0.0007, 0.0007)
        lng = cluster2_lng + random.uniform(-0.0009, 0.0009)
        status = random.choice(["New", "InProgress", "Resolved"])
        rating = random.choice([1, 2, 3]) if status == "Resolved" else None
        created = now - timedelta(days=random.randint(1, 35))
        resolved = created + timedelta(days=random.randint(2, 12)) if status == "Resolved" else None
        issues_to_insert.append((lat, lng, "Район зупинки та переходу", "Освітлення / Дороги", text, status, next_issue_code(), rating, True, created, resolved))

    petitions_to_insert.append((
        next_pet_code(),
        "Освітлення переходу та ремонт дороги біля зупинки",
        "Просимо відновити ліхтарі вздовж переходу та залатати дорожню яму біля зупинки громадського транспорту.",
        "Безпека руху", 100, 64, now + timedelta(days=45), "Active", cluster2_lng, cluster2_lat, True, now - timedelta(days=12)
    ))

    citywide_petitions = [
        ("Покращення графіка автобусів у вечірній час", "Потрібно додати вечірні рейси комунального транспорту після 21:00, щоб люди могли дістатися додому з роботи.", "Транспорт", 85),
        ("Продовження роботи громадського транспорту ввечері", "Просимо продовжити рух автобусів і тролейбусів до 22:30 та зменшити інтервал очікування на зупинках.", "Транспорт", 52),
        ("Більше вечірніх маршрутів автобусів по місту", "У вечірні години неможливо виїхати зі спальних районів, потрібно збільшити кількість транспорту на лініях.", "Транспорт", 41),
        ("Оновлення розкладу руху тролейбусів і автобусів", "Вимагаємо стабільного вечірнього графіка громадського транспорту для усіх районів міста.", "Транспорт", 29),
    ]
    for title, desc, cat, votes in citywide_petitions:
        petitions_to_insert.append((
            next_pet_code(), title, desc, cat, 100, votes, now + timedelta(days=60), "Active", None, None, True, now - timedelta(days=random.randint(3, 25))
        ))

    noise_templates = [
        ("Комунікації", "Протікає труба у дворі житлового будинку"),
        ("Благоустрій", "Не скошена трава на газоні біля під'їзду"),
        ("Дороги", "Потрібно оновити розмітку на перехресті"),
        ("Освітлення", "Мерехтить один ліхтар у парку"),
        ("Транспорт", "Незручна лавка на кінцевій зупинці"),
        ("Шум", "Гучна музика з літнього майданчика після 23:00"),
        ("Безпека", "Відкритий люк у зеленій зоні за гаражами"),
        ("Екологія", "Пошкоджене дерево може впасти на парковку"),
    ]
    for _ in range(230):
        cat, text = random.choice(noise_templates)
        lat = 51.495 + random.uniform(-0.025, 0.025)
        lng = 31.290 + random.uniform(-0.035, 0.035)
        status = random.choice(["New", "InProgress", "Resolved"])
        rating = random.choice([3, 4, 5]) if status == "Resolved" else None
        created = now - timedelta(days=random.randint(1, 90))
        resolved = created + timedelta(days=random.randint(1, 14)) if status == "Resolved" else None
        issues_to_insert.append((lat, lng, None, cat, f"{text} (ділянка {random.randint(1, 99)})", status, next_issue_code(), rating, True, created, resolved))

    cur.executemany(
        '''
        INSERT INTO "CityIssues"
        ("Lat", "Lng", "AddressStr", "Category", "Description", "Status", "TrackingNumber", "UserRating", "IsSynthetic", "CreatedAt", "ResolvedAt")
        VALUES (%s, %s, %s, %s, %s, %s, %s, %s, %s, %s, %s)
        ''',
        issues_to_insert
    )

    for p in petitions_to_insert:
        if p[8] is not None and p[9] is not None:
            cur.execute(
                '''
                INSERT INTO "Petitions"
                ("TrackingNumber", "Title", "Description", "Category", "TargetSignatures", "CurrentSignatures", "Deadline", "Status", "Location", "IsSynthetic", "CreatedAt")
                VALUES (%s, %s, %s, %s, %s, %s, %s, %s, ST_SetSRID(ST_MakePoint(%s, %s), 4326), %s, %s)
                ''',
                p
            )
        else:
            cur.execute(
                '''
                INSERT INTO "Petitions"
                ("TrackingNumber", "Title", "Description", "Category", "TargetSignatures", "CurrentSignatures", "Deadline", "Status", "Location", "IsSynthetic", "CreatedAt")
                VALUES (%s, %s, %s, %s, %s, %s, %s, %s, NULL, %s, %s)
                ''',
                (p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7], p[10], p[11])
            )

    conn.commit()
    cur.close()
    conn.close()
    print(f"OK: {len(issues_to_insert)} issues, {len(petitions_to_insert)} petitions inserted.")

if __name__ == "__main__":
    main()