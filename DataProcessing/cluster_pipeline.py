import os
import json
import math
import time
from datetime import datetime, timezone
import numpy as np
import psycopg2
from sklearn.cluster import DBSCAN
from sklearn.metrics import silhouette_score
from sklearn.metrics.pairwise import cosine_similarity
from google import genai

DATABASE_URL = os.environ["DATABASE_URL"]
GEMINI_API_KEY = os.environ["GEMINI_API_KEY"]

EARTH_RADIUS_M = 6371000.0
GEO_EPS_METERS = 250.0
MIN_SAMPLES = 3
SEMANTIC_THRESHOLD_LOCAL = 0.65
SEMANTIC_THRESHOLD_CITYWIDE = 0.68

client = genai.Client(api_key=GEMINI_API_KEY)

def get_embeddings(texts):
    embeddings = []
    batch_size = 50
    for i in range(0, len(texts), batch_size):
        batch = texts[i:i + batch_size]
        while True:
            try:
                res = client.models.embed_content(
                    model="gemini-embedding-001",
                    contents=batch
                )
                for item in res.embeddings:
                    embeddings.append(list(item.values))
                break
            except Exception as e:
                if "429" in str(e) or "RESOURCE_EXHAUSTED" in str(e):
                    print("Rate limit 429, waiting 65s...")
                    time.sleep(65)
                else:
                    raise
        if i + batch_size < len(texts):
            time.sleep(2)
    return embeddings

def compute_priority(incidents_count, petitions_count, total_votes, ratings, has_building):
    inc_score = min(35.0, incidents_count * 3.0)
    pet_score = min(20.0, petitions_count * 10.0)
    vote_score = min(25.0, total_votes * 0.3)

    if ratings:
        avg_rating = sum(ratings) / len(ratings)
        rating_penalty = max(0.0, (5.0 - avg_rating) / 4.0) * 10.0
    else:
        rating_penalty = 0.0

    building_bonus = 10.0 if has_building else 0.0
    total = round(min(100.0, inc_score + pet_score + vote_score + rating_penalty + building_bonus), 1)

    breakdown = {
        "incidents_score": round(inc_score, 1),
        "petitions_score": round(pet_score, 1),
        "votes_score": round(vote_score, 1),
        "rating_penalty": round(rating_penalty, 1),
        "building_proximity_bonus": round(building_bonus, 1),
        "total": total
    }
    return total, breakdown

def main():
    conn = psycopg2.connect(DATABASE_URL)
    cur = conn.cursor()

    cur.execute('''
        SELECT "Id", "Lat", "Lng", "Category", "Description", "UserRating", "EmbeddingJson"
        FROM "CityIssues"
        WHERE "IsSynthetic" = TRUE;
    ''')
    issues = cur.fetchall()

    cur.execute('''
        SELECT "Id", "Title", "Description", "Category", "CurrentSignatures",
               ST_Y("Location") AS lat, ST_X("Location") AS lng, "EmbeddingJson"
        FROM "Petitions"
        WHERE "IsSynthetic" = TRUE;
    ''')
    petitions = cur.fetchall()

    missing_issue_idx = [i for i, row in enumerate(issues) if not row[6]]
    if missing_issue_idx:
        texts = [f"{issues[i][3]}. {issues[i][4]}" for i in missing_issue_idx]
        embs = get_embeddings(texts)
        for idx, emb in zip(missing_issue_idx, embs):
            emb_json = json.dumps(emb)
            cur.execute(
                'UPDATE "CityIssues" SET "EmbeddingJson" = %s WHERE "Id" = %s;',
                (emb_json, issues[idx][0])
            )
            issues[idx] = (*issues[idx][:6], emb)
        conn.commit()
    for i, row in enumerate(issues):
        if isinstance(row[6], str):
            issues[i] = (*row[:6], json.loads(row[6]))

    missing_pet_idx = [i for i, row in enumerate(petitions) if not row[7]]
    if missing_pet_idx:
        texts = [f"{petitions[i][3]}. {petitions[i][1]}. {petitions[i][2]}" for i in missing_pet_idx]
        embs = get_embeddings(texts)
        for idx, emb in zip(missing_pet_idx, embs):
            emb_json = json.dumps(emb)
            cur.execute(
                'UPDATE "Petitions" SET "EmbeddingJson" = %s WHERE "Id" = %s;',
                (emb_json, petitions[idx][0])
            )
            petitions[idx] = (*petitions[idx][:7], emb)
        conn.commit()
    for i, row in enumerate(petitions):
        if isinstance(row[7], str):
            petitions[i] = (*row[:7], json.loads(row[7]))

    cur.execute('DELETE FROM "IssueClusters" WHERE "IsSyntheticRun" = TRUE;')
    conn.commit()

    local_items = []
    for row in issues:
        if not row[6]:
            continue
        local_items.append({
            "type": "Incident",
            "id": row[0],
            "lat": row[1],
            "lng": row[2],
            "category": row[3],
            "text": row[4],
            "votes": 0,
            "rating": row[5],
            "emb": np.array(row[6], dtype=np.float32)
        })

    citywide_petitions = []
    for row in petitions:
        if not row[7]:
            continue
        if row[5] is not None and row[6] is not None:
            local_items.append({
                "type": "Petition",
                "id": row[0],
                "lat": row[5],
                "lng": row[6],
                "category": row[3],
                "text": f"{row[1]}. {row[2]}",
                "votes": row[4],
                "rating": None,
                "emb": np.array(row[7], dtype=np.float32)
            })
        else:
            citywide_petitions.append({
                "type": "Petition",
                "id": row[0],
                "category": row[3],
                "title": row[1],
                "text": f"{row[1]}. {row[2]}",
                "votes": row[4],
                "emb": np.array(row[7], dtype=np.float32)
            })

    coords_rad = np.radians([[x["lat"], x["lng"]] for x in local_items])
    db = DBSCAN(
        eps=GEO_EPS_METERS / EARTH_RADIUS_M,
        min_samples=MIN_SAMPLES,
        metric="haversine"
    ).fit(coords_rad)
    labels = db.labels_

    unique_labels = [l for l in set(labels) if l != -1]
    noise_count = list(labels).count(-1)
    print(f"DBSCAN geo-clusters found: {len(unique_labels)}, noise points filtered: {noise_count}")

    if len(unique_labels) >= 2:
        non_noise_mask = labels != -1
        sil = silhouette_score(coords_rad[non_noise_mask], labels[non_noise_mask], metric="haversine")
        print(f"Geo DBSCAN Silhouette Score: {sil:.4f}")

    now = datetime.now(timezone.utc)
    clusters_created = 0

    for lbl in unique_labels:
        group = [local_items[i] for i in range(len(local_items)) if labels[i] == lbl]
        emb_matrix = np.vstack([x["emb"] for x in group])
        sim_matrix = cosine_similarity(emb_matrix)
        mean_sim = sim_matrix.mean(axis=1)

        filtered = []
        for item, sim in zip(group, mean_sim):
            if sim >= SEMANTIC_THRESHOLD_LOCAL:
                filtered.append((item, float(sim)))

        if len(filtered) < MIN_SAMPLES:
            continue

        avg_lat = sum(x[0]["lat"] for x in filtered) / len(filtered)
        avg_lng = sum(x[0]["lng"] for x in filtered) / len(filtered)

        cur.execute('''
            SELECT "Id"
            FROM "Buildings"
            WHERE "Location" IS NOT NULL
              AND ST_DWithin(
                    "Location"::geography,
                    ST_SetSRID(ST_MakePoint(%s, %s), 4326)::geography,
                    100
                  )
            ORDER BY ST_Distance(
                    "Location"::geography,
                    ST_SetSRID(ST_MakePoint(%s, %s), 4326)::geography
                  )
            LIMIT 1;
        ''', (avg_lng, avg_lat, avg_lng, avg_lat))
        b_row = cur.fetchone()
        linked_building_id = b_row[0] if b_row else None

        inc_count = sum(1 for x in filtered if x[0]["type"] == "Incident")
        pet_count = sum(1 for x in filtered if x[0]["type"] == "Petition")
        total_votes = sum(x[0]["votes"] for x in filtered)
        ratings = [x[0]["rating"] for x in filtered if x[0]["rating"] is not None]

        score, breakdown = compute_priority(
            inc_count, pet_count, total_votes, ratings, linked_building_id is not None
        )

        lead_cat = filtered[0][0]["category"]
        auto_title = f"Кластер: {lead_cat} ({inc_count} скарг, {pet_count} петицій)"
        summary = f"Автоматично об'єднано {len(filtered)} географічно та семантично близьких звернень у радіусі {int(GEO_EPS_METERS)} м."

        cur.execute('''
            INSERT INTO "IssueClusters"
            ("AutoTitle", "Summary", "ClusterType", "Centroid", "LinkedBuildingId",
             "PriorityScore", "PriorityBreakdownJson", "IncidentsCount", "PetitionsCount",
             "TotalVotes", "IsSyntheticRun", "UpdatedAt")
            VALUES (%s, %s, %s, ST_SetSRID(ST_MakePoint(%s, %s), 4326), %s,
                    %s, %s, %s, %s, %s, TRUE, %s)
            RETURNING "Id";
        ''', (
            auto_title, summary, "Local", avg_lng, avg_lat, linked_building_id,
            score, json.dumps(breakdown), inc_count, pet_count, total_votes, now
        ))
        cluster_id = cur.fetchone()[0]

        for item, sim in filtered:
            cur.execute('''
                INSERT INTO "IssueClusterMembers" ("ClusterId", "EntityType", "EntityId", "SimilarityScore")
                VALUES (%s, %s, %s, %s);
            ''', (cluster_id, item["type"], item["id"], round(sim, 4)))

        clusters_created += 1

    if len(citywide_petitions) >= 2:
        emb_matrix = np.vstack([x["emb"] for x in citywide_petitions])
        sim_matrix = cosine_similarity(emb_matrix)
        visited = set()

        for i in range(len(citywide_petitions)):
            if i in visited:
                continue
            members = [(citywide_petitions[i], 1.0)]
            visited.add(i)
            for j in range(i + 1, len(citywide_petitions)):
                if j not in visited and sim_matrix[i][j] >= SEMANTIC_THRESHOLD_CITYWIDE:
                    members.append((citywide_petitions[j], float(sim_matrix[i][j])))
                    visited.add(j)

            if len(members) >= 2:
                pet_count = len(members)
                total_votes = sum(x[0]["votes"] for x in members)
                score, breakdown = compute_priority(0, pet_count, total_votes, [], False)
                lead_title = members[0][0]["title"]
                auto_title = f"Загальноміський кластер: {lead_title}"
                summary = f"Семантично об'єднано {pet_count} схожих загальноміських петицій ({total_votes} голосів сумарно)."

                cur.execute('''
                    INSERT INTO "IssueClusters"
                    ("AutoTitle", "Summary", "ClusterType", "Centroid", "LinkedBuildingId",
                     "PriorityScore", "PriorityBreakdownJson", "IncidentsCount", "PetitionsCount",
                     "TotalVotes", "IsSyntheticRun", "UpdatedAt")
                    VALUES (%s, %s, %s, NULL, NULL, %s, %s, 0, %s, %s, TRUE, %s)
                    RETURNING "Id";
                ''', (
                    auto_title, summary, "CityWide", score, json.dumps(breakdown),
                    pet_count, total_votes, now
                ))
                cluster_id = cur.fetchone()[0]

                for item, sim in members:
                    cur.execute('''
                        INSERT INTO "IssueClusterMembers" ("ClusterId", "EntityType", "EntityId", "SimilarityScore")
                        VALUES (%s, %s, %s, %s);
                    ''', (cluster_id, "Petition", item["id"], round(sim, 4)))

                clusters_created += 1

    conn.commit()
    cur.close()
    conn.close()
    print(f"OK: {clusters_created} clusters saved to IssueClusters.")

if __name__ == "__main__":
    main()