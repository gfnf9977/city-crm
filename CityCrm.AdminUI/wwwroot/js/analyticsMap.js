window.analyticsMap = {
    map: null,
    layerGroup: null,
    render: function (elementId, clusters) {
        const el = document.getElementById(elementId);
        if (!el || typeof L === 'undefined') return;

        if (this.map) {
            this.map.remove();
            this.map = null;
        }

        const localClusters = (clusters || []).filter(c => c.lat !== null && c.lng !== null && c.lat !== undefined && c.lng !== undefined);
        const center = localClusters.length > 0 ? [localClusters[0].lat, localClusters[0].lng] : [51.4982, 31.2893];

        this.map = L.map(elementId).setView(center, 13);

        L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; OpenStreetMap'
        }).addTo(this.map);

        this.layerGroup = L.layerGroup().addTo(this.map);

        const bounds = [];
        localClusters.forEach(c => {
            const score = c.priorityScore || 0;
            const color = score >= 60 ? '#dc3545' : score >= 35 ? '#fd7e14' : '#0d6efd';
            const radius = Math.max(80, Math.min(280, 60 + score * 2.5));

            const circle = L.circle([c.lat, c.lng], {
                color: color,
                fillColor: color,
                fillOpacity: 0.35,
                weight: 2,
                radius: radius
            });

            const addrLine = c.linkedBuildingAddress
                ? `<div style="margin-top:4px;"><strong>Будівля:</strong> ${c.linkedBuildingAddress}</div>`
                : '';

            let breakdownHtml = '';
            if (c.priorityBreakdownJson) {
                try {
                    const b = JSON.parse(c.priorityBreakdownJson);
                    const parts = Object.entries(b).map(([k, v]) => `${k}: <strong>${v}</strong>`);
                    if (parts.length > 0) {
                        breakdownHtml = `<div style="margin-top:6px;font-size:12px;color:#555;">${parts.join(' · ')}</div>`;
                    }
                } catch {}
            }

            circle.bindPopup(`
                <div style="min-width:220px;">
                    <div style="font-weight:700;margin-bottom:4px;">${c.autoTitle}</div>
                    <div>
                        <span style="display:inline-block;padding:2px 6px;border-radius:4px;background:${color};color:#fff;font-size:12px;font-weight:600;">
                            PriorityScore: ${score}/100
                        </span>
                    </div>
                    <div style="margin-top:6px;font-size:13px;">
                        ${c.incidentsCount} скарг + ${c.petitionsCount} петицій (${c.totalVotes} голосів)
                    </div>
                    ${addrLine}
                    ${breakdownHtml}
                </div>
            `);

            circle.addTo(this.layerGroup);
            bounds.push([c.lat, c.lng]);
        });

        if (bounds.length > 1) {
            this.map.fitBounds(bounds, { padding: [30, 30] });
        }
    }
};