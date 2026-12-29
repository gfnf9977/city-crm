window.toggleMuralVisited = (id) => {
    if (window.leafletMap && window.leafletMap.dotNetRef) {
        window.leafletMap.dotNetRef.invokeMethodAsync('ToggleMuralVisited', id);
    }
};

window.editMural = (id) => {
    if (window.leafletMap && window.leafletMap.dotNetRef) {
        window.leafletMap.dotNetRef.invokeMethodAsync('OpenEditMuralModal', id);
    }
};

window.deleteMural = (id) => {
    if (window.leafletMap && window.leafletMap.dotNetRef) {
        window.leafletMap.dotNetRef.invokeMethodAsync('DeleteMuralById', id);
    }
};

window.leafletMap = {
    mapInstance: null,
    buildingsCluster: null,
    issuesCluster: null,
    polygonsLayer: null,
    muralsLayer: null,
    routeLayer: null,
    routingControl: null,
    dotNetRef: null,
    pickingMode: false,
    moveTimeout: null,

    networkLogos: {
        "АТБ-Маркет": "img/networks/atb.png",
        "Нова Пошта": "img/networks/novaposhta.png",
    },

    init: function (elementId, dotNetObj) {
        if (this.mapInstance !== null) {
            this.mapInstance.off();
            this.mapInstance.remove();
        }

        this.dotNetRef = dotNetObj;
        this.mapInstance = L.map(elementId).setView([51.4938, 31.2953], 13);
        L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19, attribution: '© OpenStreetMap'
        }).addTo(this.mapInstance);

        this.buildingsCluster = L.markerClusterGroup({
            showCoverageOnHover: false,
            maxClusterRadius: 40
        }).addTo(this.mapInstance);

        this.issuesCluster = L.markerClusterGroup({
            showCoverageOnHover: false,
            maxClusterRadius: 40,
            iconCreateFunction: function(cluster) {
                return L.divIcon({ html: '<div style="background-color:rgba(220,53,69,0.8); color:white; border-radius:15px; text-align:center; line-height:30px; font-weight:bold;">' + cluster.getChildCount() + '</div>', className: 'issue-cluster', iconSize: L.point(30, 30) });
            }
        }).addTo(this.mapInstance);

        this.polygonsLayer = L.featureGroup().addTo(this.mapInstance);

        this.mapInstance.on('click', (e) => {
            if (this.pickingMode && this.dotNetRef) {
                this.disableIssuePicker();
                this.dotNetRef.invokeMethodAsync('OnMapClicked', e.latlng.lat, e.latlng.lng);
            }
        });

        this.mapInstance.on('moveend', () => {
            if (this.moveTimeout) clearTimeout(this.moveTimeout);

            this.moveTimeout = setTimeout(() => {
                if (this.dotNetRef) {
                    let bounds = this.mapInstance.getBounds();
                    let bboxStr = `${bounds.getWest()},${bounds.getSouth()},${bounds.getEast()},${bounds.getNorth()}`;
                    this.dotNetRef.invokeMethodAsync('OnMapMoved', bboxStr);
                }
            }, 400);
        });
    },

    enableIssuePicker: function () {
        this.pickingMode = true;
        document.getElementById('map').style.cursor = 'crosshair';
    },

    disableIssuePicker: function () {
        this.pickingMode = false;
        document.getElementById('map').style.cursor = 'grab';
    },

    loadData: function (locations, isAdmin, isSearchActive = false, isBackgroundUpdate = false) {
        if (!this.mapInstance) return;

        this.buildingsCluster.clearLayers();
        
        if (this.polygonsLayer) {
            this.polygonsLayer.clearLayers();
        }

        let newMarkerLayers = [];

        locations.forEach(loc => {
            let tooltipContent = "";
            let tooltipOptions = { sticky: true };

            if (isAdmin) {
                let hasNotesIcon = loc.notes ? ' <span title="Є примітки">📝</span>' : '';
                tooltipContent = `<b>${loc.address}</b>${hasNotesIcon}<br/>Тип забудови: ${loc.buildingType}`;
            } else {
                let bizNames = "Заклад";
                if (loc.premises && loc.premises.length > 0) {
                    let namesArray = loc.premises.map(p => p.businessName ? p.businessName : p.businessCategory);
                    let uniqueNames = [...new Set(namesArray)];
                    bizNames = uniqueNames.join('<br/>');
                }

                if (isSearchActive) {
                    tooltipContent = `<div class="text-center text-primary fw-bold" style="font-size: 0.85rem; line-height: 1.1;">${bizNames}</div>`;
                    tooltipOptions = { permanent: true, direction: "center", opacity: 0.95 };
                } else {
                    tooltipContent = `<div class="text-center" style="line-height: 1.2;">
                                        <b style="font-size: 0.85rem;">${bizNames}</b><br/>
                                        <span class="text-muted" style="font-size: 0.75rem;">${loc.address}</span>
                                      </div>`;
                }
            }

            let actionButtons = (loc.lat && loc.lng && loc.lat !== 0) 
                ? `<div class="d-flex gap-1 ms-2" style="flex-shrink: 0;">
                       <div class="btn-group shadow-sm" role="group">
                           <a href="https://www.google.com/maps/dir/?api=1&destination=${loc.lat},${loc.lng}" 
                              target="_blank" 
                              class="btn btn-sm btn-light border px-2 py-1 d-flex align-items-center" 
                              title="Прокласти маршрут (Google Maps)">
                              <img src="https://www.google.com/s2/favicons?domain=maps.google.com&sz=32" alt="Google Maps" style="width:16px; height:16px;" />
                           </a>
                           <a href="https://www.waze.com/ul?ll=${loc.lat},${loc.lng}&navigate=yes" 
                              target="_blank" 
                              class="btn btn-sm btn-light border-top border-bottom border-end px-2 py-1 d-flex align-items-center" 
                              title="Прокласти маршрут (Waze)">
                              <img src="https://www.google.com/s2/favicons?domain=waze.com&sz=32" alt="Waze" style="width:16px; height:16px;" />
                           </a>
                       </div>
                       <a href="https://www.google.com/maps/@?api=1&map_action=pano&viewpoint=${loc.lat},${loc.lng}" 
                          target="_blank" 
                          class="btn btn-sm btn-light border shadow-sm px-2 py-1 d-flex align-items-center" 
                          title="Відкрити панораму (Street View)">
                          <i class="bi bi-eye-fill text-primary"></i>
                       </a>
                   </div>` 
                : '';

            let popupContent = `
                <div style="min-width: 220px; max-width: 300px;">
                    <div class="d-flex justify-content-between align-items-start border-bottom pb-2 mb-2">
                        <h6 class="mb-0 text-primary pe-1" style="line-height: 1.3;">${loc.address}</h6>
                        ${actionButtons}
                    </div>
            `;

            let badges = '';
            if (loc.hasShelter) badges += '<span class="badge bg-success me-1 mb-2 shadow-sm"><i class="bi bi-shield-shaded"></i> Укриття</span>';
            if (badges !== '') popupContent += `<div>${badges}</div>`;

            if (isAdmin) {
                popupContent += `
                    <div class="mb-2" style="font-size: 0.85rem;">
                        <strong>Тип:</strong> ${loc.buildingType}<br/>
                        <strong>Стан:</strong> ${loc.condition}
                    </div>
                `;
                if (loc.notes) popupContent += `<div class="alert alert-warning p-2 mb-2" style="font-size: 0.8rem;"><strong>Примітки:</strong><br/>${loc.notes}</div>`;

                let statusSummary = {};
                if (loc.premises) {
                    loc.premises.forEach(p => { statusSummary[p.status] = (statusSummary[p.status] || 0) + 1; });
                }
                if (Object.keys(statusSummary).length > 0) {
                    popupContent += `<div class="mb-2" style="font-size: 0.85rem;"><strong>Приміщення:</strong><ul class="mb-0 ps-3">`;
                    for (const [status, count] of Object.entries(statusSummary)) {
                        popupContent += `<li>${status}: <strong>${count}</strong></li>`;
                    }
                    popupContent += `</ul></div>`;
                } else {
                    popupContent += `<div class="text-muted fst-italic mb-2" style="font-size: 0.8rem;">Немає зареєстрованих приміщень</div>`;
                }
                popupContent += `<a href="registry?highlight=${loc.id}" class="btn btn-sm btn-primary w-100 mb-1" style="color: white !important;">Відкрити в реєстрі</a>`;
            } else {
                if (loc.premises && loc.premises.length > 0) {
                    popupContent += `<div class="mt-2 d-flex flex-column gap-2">`;
                    loc.premises.forEach(p => {
                        const networkLogos = {
                            "атб": "/img/networks/atb.png",
                            "сільпо": "/img/networks/silpo.png",
                            "нова пошта": "/img/networks/novaposhta.png",
                            "розетка": "/img/networks/rozetka.png",
                            "rozетка": "/img/networks/rozetka.png",
                            "wog": "/img/networks/wog.png",
                            "окко": "/img/networks/okko.png"
                        };

                        let brandLogoUrl = null;
                        let bizName = p.businessName ? p.businessName : "Заклад / Послуги";

                        if (p.businessName) {
                            let bNameLower = p.businessName.toLowerCase().trim();
                            console.log("🔎 Шукаємо лого для:", bNameLower);

                            for (let brandKey in networkLogos) {
                                if (bNameLower.includes(brandKey)) {
                                    brandLogoUrl = networkLogos[brandKey];
                                    console.log("✅ Лого ЗНАЙДЕНО:", brandLogoUrl);
                                    break;
                                }
                            }
                        }

                        let titleIconHtml = "";
                        if (brandLogoUrl) {
                            titleIconHtml = `<img src="${brandLogoUrl}" alt="Лого" style="width: 24px; height: 24px; object-fit: contain; margin-right: 8px; border-radius: 4px;" />`;
                        } else {
                            console.log("❌ Ставимо дефолтну іконку");
                            let catIcon = "bi-shop";
                            if (p.businessCategory === "Продукти / Супермаркет") catIcon = "bi-basket";
                            else if (p.businessCategory === "Кафе / Ресторан") catIcon = "bi-cup-hot";
                            else if (p.businessCategory === "СТО / Автомийка") catIcon = "bi-tools";
                            else if (p.businessCategory === "Аптека / Медицина") catIcon = "bi-capsule";
                            
                            titleIconHtml = `<i class="bi ${catIcon} text-primary me-2 fs-5"></i>`;
                        }

                        let bizDesc = p.businessDescription ? `<div class="mt-1 text-secondary" style="font-size: 0.8rem; line-height: 1.2;">${p.businessDescription}</div>` : "";
                        let bizCat = p.businessCategory ? `<div class="text-muted d-inline-block" style="font-size: 0.75rem;">${p.businessCategory}</div>` : "";
                        let incBadge = p.isInclusive ? `<span class="badge bg-primary ms-2 shadow-sm" style="font-size: 0.65rem;"><i class="bi bi-person-wheelchair"></i> Безбар'єрно</span>` : "";

                        let webLinkHtml = p.referenceLink ? `<div class="mt-2"><a href="${p.referenceLink}" target="_blank" class="btn btn-sm btn-outline-info w-100 fw-bold"><i class="bi bi-globe"></i> Відвідати сайт / соцмережу</a></div>` : "";

                        let rentBtnHtml = '';
                        if (!isAdmin && p.status === 'Вільне' && p.ownership === 'Комунальна' && p.type === 'Комерційна') {
                            if (p.prozorroLink) {
                                rentBtnHtml = `<div class="mt-2"><a href="${p.prozorroLink}" target="_blank" class="btn btn-sm btn-primary w-100 fw-bold" style="color: white !important;"><i class="bi bi-box-arrow-up-right"></i> Взяти участь на Prozorro</a></div>`;
                            } else {
                                rentBtnHtml = `<div class="mt-2"><a href="investors?premiseId=${p.id}" class="btn btn-sm btn-success w-100 fw-bold" style="color: white !important;"><i class="bi bi-hammer"></i> Ініціювати аукціон</a></div>`;
                            }
                        }

                        let scheduleHtml = '';
                        if (p.workingHours) {
                            try {
                                let schedule = JSON.parse(p.workingHours);
                                const daysMap = ["Нд", "Пн", "Вт", "Ср", "Чт", "Пт", "Сб"];
                                const todayStr = daysMap[new Date().getDay()];
                                let todaySchedule = schedule[todayStr];

                                let statusText = "🔴 Зачинено";
                                let statusColor = "text-danger";

                                if (todaySchedule && (todaySchedule.IsWorking || todaySchedule.isWorking)) {
                                    let openTime = (todaySchedule.Open || todaySchedule.open).substring(0, 5);
                                    let closeTime = (todaySchedule.Close || todaySchedule.close).substring(0, 5);
                                    
                                    let now = new Date();
                                    let currentTime = now.getHours().toString().padStart(2, '0') + ":" + now.getMinutes().toString().padStart(2, '0');

                                    if (openTime === "00:00" && closeTime === "23:59") {
                                        statusText = `🟢 Цілодобово 24/7`;
                                        statusColor = "text-success";
                                    } else if (currentTime >= openTime && currentTime < closeTime) {
                                        statusText = `🟢 Відчинено до ${closeTime}`;
                                        statusColor = "text-success";
                                    } else if (currentTime < openTime) {
                                        statusText = `🟠 Відчиниться о ${openTime}`;
                                        statusColor = "text-warning text-dark";
                                    }
                                }

                                let fullScheduleHtml = `<div class="mt-2 d-none" style="font-size: 0.75rem; border-left: 2px solid #dee2e6; padding-left: 8px;">`;
                                const orderedDays = ["Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Нд"];
                                orderedDays.forEach(d => {
                                    let s = schedule[d];
                                    let isToday = d === todayStr;
                                    let rowHtml = `<div class="d-flex justify-content-between mb-1">
                                                    <span class="${isToday ? 'fw-bold text-dark' : 'text-muted'}">${d}</span>`;
                                    if (s && (s.IsWorking || s.isWorking)) {
                                        let op = (s.Open || s.open).substring(0, 5);
                                        let cl = (s.Close || s.close).substring(0, 5);
                                        if (op === "00:00" && cl === "23:59") rowHtml += `<span class="${isToday ? 'fw-bold text-success' : 'text-success'}">Цілодобово</span>`;
                                        else rowHtml += `<span class="${isToday ? 'fw-bold text-dark' : 'text-secondary'}">${op} - ${cl}</span>`;
                                    } else rowHtml += `<span class="text-danger ${isToday ? 'fw-bold' : ''}" style="font-size: 0.7rem;">Вихідний</span>`;
                                    rowHtml += `</div>`;
                                    fullScheduleHtml += rowHtml;
                                });
                                fullScheduleHtml += `</div>`;

                                scheduleHtml = `
                                    <div class="mt-2 pt-2 border-top border-light">
                                        <div class="d-flex justify-content-between align-items-center ${statusColor} fw-bold"
                                             style="font-size: 0.8rem; cursor: pointer; user-select: none;"
                                             onclick="this.nextElementSibling.classList.toggle('d-none'); let i = this.querySelector('i'); i.classList.toggle('bi-chevron-down'); i.classList.toggle('bi-chevron-up');">
                                            <span>${statusText}</span>
                                            <i class="bi bi-chevron-down text-muted"></i>
                                        </div>
                                        ${fullScheduleHtml}
                                    </div>
                                `;
                            } catch (e) { console.error("Parse error:", e); }
                        }

                        popupContent += `
                            <div class="card shadow-sm border-0" style="background-color: #f8f9fa;">
                                <div class="card-body p-2">
                                    <div class="fw-bold text-dark d-flex align-items-center mb-1" style="font-size: 0.9rem;">
                                        ${titleIconHtml} ${bizName}
                                    </div>
                                    <div>${bizCat}${incBadge}</div>
                                    ${bizDesc}
                                    ${scheduleHtml}
                                    ${webLinkHtml}
                                    ${rentBtnHtml}
                                </div>
                            </div>
                        `;
                    });
                    popupContent += `</div>`;
                } else {
                    popupContent += `<div class="text-muted fst-italic mt-2" style="font-size: 0.8rem;">Інформація про заклади відсутня</div>`;
                }
            }
            popupContent += `</div>`;

            let brandLogoUrl = null;

            if (!isAdmin && loc.premises && loc.premises.length > 0) {
                for (let p of loc.premises) {
                    if (p.businessName) {
                        let bNameLower = p.businessName.toLowerCase();
                        for (let brandKey in this.networkLogos) {
                            if (bNameLower.includes(brandKey)) {
                                brandLogoUrl = this.networkLogos[brandKey];
                                break;
                            }
                        }
                    }
                    if (brandLogoUrl) break;
                }
            }

            let iconHtml = '';
            
            if (brandLogoUrl) {
                iconHtml = `
                    <div style="background: white; border-radius: 50%; width: 36px; height: 36px; display: flex; align-items: center; justify-content: center; border: 2px solid #28a745; box-shadow: 0 3px 6px rgba(0,0,0,0.4); overflow: hidden; z-index: 1000;">
                        <img src="${brandLogoUrl}" style="width: 24px; height: 24px; object-fit: contain;" />
                    </div>`;
            } else {
                let iconEmoji = "📍";
                if (loc.buildingType.includes("Багатоповерхівка") || loc.buildingType.includes("Гуртожиток") || loc.buildingType.includes("Офісний")) iconEmoji = "🏢";
                else if (loc.buildingType.includes("Приватний")) iconEmoji = "🏠";
                else if (loc.buildingType.includes("Гараж")) iconEmoji = "🚗";
                else if (loc.buildingType.includes("Промисловий")) iconEmoji = "🏭";
                else if (loc.buildingType.includes("Комерційна") || loc.buildingType.includes("Громадська")) iconEmoji = "🏪";

                iconHtml = `
                    <div style="font-size: 18px; background: white; border-radius: 50%; width: 32px; height: 32px; display: flex; align-items: center; justify-content: center; border: 2px solid #007bff; box-shadow: 0 2px 5px rgba(0,0,0,0.3);">
                        ${iconEmoji}
                    </div>`;
            }

            let customIcon = L.divIcon({
                className: 'custom-map-icon',
                html: iconHtml,
                iconSize: brandLogoUrl ? [36, 36] : [32, 32], 
                iconAnchor: brandLogoUrl ? [18, 18] : [16, 16], 
                popupAnchor: [0, -16]
            });

            if (loc.geoJson) {
                let geoJsonData = JSON.parse(loc.geoJson);
                let polyColor = loc.condition === 'В експлуатації' ? '#28a745' : '#007bff';
                if (loc.condition === 'Зруйновано (бойові дії)' || loc.condition === 'Аварійне') polyColor = '#dc3545';

                let polygon = L.geoJSON(geoJsonData, { style: { color: polyColor, weight: 2, fillOpacity: 0.4 } });
                polygon.on('mouseover', function () { this.setStyle({ fillOpacity: 0.7 }); });
                polygon.on('mouseout', function () { this.setStyle({ fillOpacity: 0.4 }); });
                polygon.bindTooltip(tooltipContent, tooltipOptions);
                polygon.bindPopup(popupContent);
                
                polygon.addTo(this.polygonsLayer);
            }
            else if (loc.lat !== undefined && loc.lng !== undefined && loc.lat !== 0) {
                let marker = L.marker([loc.lat, loc.lng], { icon: customIcon });
                marker.bindTooltip(tooltipContent, tooltipOptions);
                marker.bindPopup(popupContent);
                
                newMarkerLayers.push(marker);
            }
        });

        if (newMarkerLayers.length > 0) {
            this.buildingsCluster.addLayers(newMarkerLayers);
        }

        if (!isBackgroundUpdate && (isSearchActive || !this.mapInstance.hasMoved)) {
            let bounds = L.latLngBounds();
            if (newMarkerLayers.length > 0) bounds.extend(this.buildingsCluster.getBounds());
            if (this.polygonsLayer.getLayers().length > 0) bounds.extend(this.polygonsLayer.getBounds());
            
            if (bounds.isValid()) {
                this.mapInstance.fitBounds(bounds, { padding: [50, 50], maxZoom: 17 });
                this.mapInstance.hasMoved = true;
            }
        }
    },

    loadIssues: function (issues) {
        if (!this.mapInstance) return;
        this.issuesCluster.clearLayers();
        let newLayers = [];

        issues.forEach(issue => {
            let emoji = "⚠️";
            let color = "#dc3545";
            if (issue.status === "InProgress") { emoji = "🛠️"; color = "#ffc107"; }
            else if (issue.status === "Resolved") { emoji = "✅"; color = "#28a745"; }
            
            let issueIcon = L.divIcon({
                className: 'issue-map-icon',
                html: `<div style="font-size: 16px; background: white; border-radius: 50%; width: 28px; height: 28px; display: flex; align-items: center; justify-content: center; border: 2px solid ${color}; box-shadow: 0 2px 5px rgba(0,0,0,0.4);">${emoji}</div>`,
                iconSize: [28, 28], iconAnchor: [14, 14], popupAnchor: [0, -14]
            });

            let statusText = issue.status === "New" ? "Нова заявка" : issue.status === "InProgress" ? "В роботі" : "Вирішено";
            let popupContent = `
                <div style="min-width: 200px;">
                    <h6 class="mb-1 text-dark border-bottom pb-1"><i class="bi bi-exclamation-triangle-fill" style="color: ${color}"></i> ${issue.category}</h6>
                    <p class="small text-muted mb-2 fst-italic">"${issue.description}"</p>
                    <div class="badge" style="background-color: ${color}">${statusText}</div>
                    <div class="text-end mt-1 text-muted" style="font-size: 0.65rem;">${new Date(issue.createdAt).toLocaleDateString()}</div>
                </div>
            `;

            let marker = L.marker([issue.lat, issue.lng], { icon: issueIcon });
            marker.bindPopup(popupContent);
            newLayers.push(marker);
        });

        if (newLayers.length > 0) {
            this.issuesCluster.addLayers(newLayers);
        }
    },

    drawStreetLine: function (geoJsonStr) {
        if (!this.mapInstance) return;

        let geoJson = JSON.parse(geoJsonStr);
        
        let streetLayer = L.geoJSON(geoJson, {
            style: { color: '#8a2be2', weight: 6, opacity: 0.8 }
        }).addTo(this.mapInstance);

        this.mapInstance.fitBounds(streetLayer.getBounds(), { padding: [50, 50], maxZoom: 16 });
        
        setTimeout(() => {
            streetLayer.setStyle({ color: '#ff00ff', weight: 8 });
            setTimeout(() => streetLayer.setStyle({ color: '#8a2be2', weight: 6 }), 500);
        }, 500);
    },

    locateUser: function () {
        if (!this.mapInstance) return;
        this.mapInstance.locate({ setView: true, maxZoom: 17, enableHighAccuracy: true });
        this.mapInstance.once('locationfound', (e) => {
            let radius = e.accuracy / 2;
            L.circle(e.latlng, { radius: radius, color: '#007bff', fillOpacity: 0.2 }).addTo(this.mapInstance);
            L.circleMarker(e.latlng, { radius: 6, color: 'white', weight: 2, fillColor: '#007bff', fillOpacity: 1 }).addTo(this.mapInstance)
                .bindTooltip("Ви знаходитесь приблизно тут", { permanent: false, direction: "top" });
        });
        this.mapInstance.once('locationerror', (e) => {
            alert("Не вдалося визначити вашу локацію. Перевірте дозволи в браузері (GPS).");
        });
    },

    loadMurals: function (murals, visitedIds, isAdmin = false) {
        if (!this.mapInstance) return;
        if (this.muralsLayer) { this.muralsLayer.clearLayers(); }
        else { this.muralsLayer = L.layerGroup().addTo(this.mapInstance); }

        let bounds = L.latLngBounds();

        murals.forEach(m => {
            let isVisited = visitedIds.includes(m.id);
            let color = isAdmin ? "#6f42c1" : (isVisited ? "#28a745" : "#6f42c1");
            let emoji = isAdmin ? "🎨" : (isVisited ? "✅" : "🎨");

            let icon = L.divIcon({
                className: 'mural-icon',
                html: `<div style="font-size:18px; background:white; border-radius:50%; width:32px; height:32px; display:flex; align-items:center; justify-content:center; border:2px solid ${color}; box-shadow:0 2px 5px rgba(0,0,0,0.4); z-index: 1000;">${emoji}</div>`,
                iconSize: [32, 32], iconAnchor: [16, 16], popupAnchor: [0, -16]
            });

            let artistName = m.artist || 'Невідомо';
            let artistHtml = m.authorSocialUrl
                ? `<a href="${m.authorSocialUrl}" target="_blank" class="text-decoration-none fw-semibold" style="color: #6f42c1;" title="Відкрити профіль автора">
                       <i class="bi bi-brush"></i> ${artistName} <i class="bi bi-box-arrow-up-right" style="font-size: 0.7rem;"></i>
                   </a>`
                : `<i class="bi bi-brush"></i> ${artistName}`;

            let actionHtml = isAdmin
                ? `<div class="d-flex gap-1 mt-2">
                       <button class="btn btn-sm btn-outline-primary flex-grow-1" onclick="window.editMural(${m.id})"><i class="bi bi-pencil"></i> Редагувати</button>
                       <button class="btn btn-sm btn-outline-danger" onclick="window.deleteMural(${m.id})"><i class="bi bi-trash"></i></button>
                   </div>`
                : (isVisited
                    ? `<button class="btn btn-sm btn-success w-100 mt-2 fw-bold" onclick="window.toggleMuralVisited(${m.id})"><i class="bi bi-check-all"></i> Відвідано (скасувати)</button>`
                    : `<button class="btn btn-sm text-white w-100 mt-2 fw-bold" style="background-color: #6f42c1;" onclick="window.toggleMuralVisited(${m.id})"><i class="bi bi-geo-alt-fill"></i> Я тут був!</button>`);

            let popupContent = `
                <div style="width: 220px;">
                    <a href="${m.photoUrl}" target="_blank" title="Відкрити на весь екран">
                        <img src="${m.photoUrl}" alt="${m.title}" 
                             style="width:100%; height:140px; object-fit:cover; border-radius:6px; margin-bottom: 8px; cursor:zoom-in; transition: opacity 0.2s;" 
                             onmouseover="this.style.opacity=0.85" 
                             onmouseout="this.style.opacity=1" />
                    </a>
                    <h6 class="fw-bold mb-1" style="color: ${color};">${m.title}</h6>
                    <div class="text-muted small mb-1"><i class="bi bi-geo-alt-fill text-danger"></i> ${m.address}</div>
                    <div class="text-muted small mb-1">${artistHtml}</div>
                    <div class="small fst-italic mb-2" style="line-height: 1.2;">${m.description}</div>
                    ${actionHtml}
                </div>
            `;

            let marker = L.marker([m.lat, m.lng], { icon: icon });
            marker.bindPopup(popupContent);
            this.muralsLayer.addLayer(marker);
            bounds.extend([m.lat, m.lng]);
        });

        if (bounds.isValid() && murals.length > 0) {
            this.mapInstance.fitBounds(bounds, { padding: [50, 50], maxZoom: 15 });
        }
    },

    clearMurals: function () {
        if (this.muralsLayer) this.muralsLayer.clearLayers();
        if (this.routingControl) { this.mapInstance.removeControl(this.routingControl); this.routingControl = null; }
        if (this.routeLayer) { this.mapInstance.removeLayer(this.routeLayer); this.routeLayer = null; }
    },

    getUserLocationForRoute: function () {
        if (!this.mapInstance) return;
        
        this.mapInstance.off('locationfound');
        this.mapInstance.off('locationerror');

        this.mapInstance.locate({ setView: false, maxZoom: 16 });
        
        this.mapInstance.once('locationfound', (e) => {
            this.dotNetRef.invokeMethodAsync('OnLocationFoundForRoute', e.latlng.lat, e.latlng.lng);
        });
        
        this.mapInstance.once('locationerror', (e) => {
            alert("Помилка геолокації. Буде використано центр Чернігова (Красна площа) для старту.");
            this.dotNetRef.invokeMethodAsync('OnLocationFoundForRoute', 51.4938, 31.2953);
        });
    },

    drawMuralRoute: function (startLat, startLng, routeMurals, isRoundTrip = false) {
        if (this.routingControl) {
            this.mapInstance.removeControl(this.routingControl);
            this.routingControl = null;
        }
        if (this.routeLayer) {
            this.mapInstance.removeLayer(this.routeLayer);
            this.routeLayer = null;
        }

        this.routeLayer = L.featureGroup().addTo(this.mapInstance);

        let startIcon = L.divIcon({
            className: 'start-marker',
            html: `<div style="background-color: #0dcaf0; color: white; width: 36px; height: 36px; border-radius: 50%; display: flex; align-items: center; justify-content: center; border: 3px solid white; box-shadow: 0 2px 5px rgba(0,0,0,0.5); font-size: 18px; z-index: 2000;">🏃</div>`,
            iconSize: [36, 36],
            iconAnchor: [18, 18],
            popupAnchor: [0, -18]
        });
        let startPopup = isRoundTrip
            ? "<div class='fw-bold text-center mb-0'>📍 Точка старту / фінішу</div>"
            : "<div class='fw-bold text-center mb-0'>📍 Точка старту</div>";

        L.marker([startLat, startLng], { icon: startIcon })
            .bindPopup(startPopup)
            .addTo(this.routeLayer);

        let waypoints = [L.latLng(startLat, startLng)];
        routeMurals.forEach(m => {
            waypoints.push(L.latLng(m.lat, m.lng));
        });

        if (isRoundTrip && routeMurals.length > 0) {
            waypoints.push(L.latLng(startLat, startLng));
        }

        this.routingControl = L.Routing.control({
            waypoints: waypoints,
            router: L.Routing.osrmv1({
                language: 'uk',
                profile: 'driving'
            }),
            lineOptions: {
                styles: [{ color: '#6f42c1', opacity: 0.8, weight: 6 }]
            },
            createMarker: function (i, waypoint, n) {
                if (i === 0 || (isRoundTrip && i === n - 1)) return null;

                let numberIcon = L.divIcon({
                    className: 'route-number-marker',
                    html: `<div style="background-color: #ffc107; color: #000; width: 24px; height: 24px; border-radius: 50%; display: flex; align-items: center; justify-content: center; font-weight: bold; border: 2px solid white; box-shadow: 0 1px 4px rgba(0,0,0,0.5); font-size: 14px; z-index: 1000;">${i}</div>`,
                    iconSize: [24, 24],
                    iconAnchor: [12, 12]
                });

                return L.marker(waypoint.latLng, { icon: numberIcon, interactive: false });
            },
            show: false,
            addWaypoints: false,
            routeWhileDragging: false,
            fitSelectedRoutes: true
        }).addTo(this.mapInstance);
    }
};