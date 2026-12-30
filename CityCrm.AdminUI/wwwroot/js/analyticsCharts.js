window.analyticsCharts = {
    instances: {},
    destroyIfExists: function (id) {
        if (this.instances[id]) {
            this.instances[id].destroy();
            delete this.instances[id];
        }
    },
    renderAll: function (summary) {
        if (typeof Chart === 'undefined' || !summary) return;

        this.destroyIfExists('chart-issues-status');
        const statusEl = document.getElementById('chart-issues-status');
        if (statusEl) {
            this.instances['chart-issues-status'] = new Chart(statusEl, {
                type: 'doughnut',
                data: {
                    labels: ['Нові', 'В роботі', 'Вирішено'],
                    datasets: [{
                        data: [summary.newIssues, summary.inProgressIssues, summary.resolvedIssues],
                        backgroundColor: ['#dc3545', '#fd7e14', '#198754'],
                        borderWidth: 1
                    }]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    plugins: { legend: { position: 'bottom' } }
                }
            });
        }

        this.destroyIfExists('chart-issues-categories');
        const catEl = document.getElementById('chart-issues-categories');
        if (catEl && summary.issuesByCategory) {
            const labels = summary.issuesByCategory.map(x => x.label);
            const values = summary.issuesByCategory.map(x => x.count);
            this.instances['chart-issues-categories'] = new Chart(catEl, {
                type: 'bar',
                data: {
                    labels: labels,
                    datasets: [{
                        label: 'Кількість інцидентів',
                        data: values,
                        backgroundColor: '#0d6efd',
                        borderRadius: 6
                    }]
                },
                options: {
                    indexAxis: 'y',
                    responsive: true,
                    maintainAspectRatio: false,
                    plugins: { legend: { display: false } },
                    scales: { x: { beginAtZero: true, ticks: { precision: 0 } } }
                }
            });
        }

        this.destroyIfExists('chart-premises-overview');
        const premEl = document.getElementById('chart-premises-overview');
        if (premEl) {
            const occupied = Math.max(0, summary.totalPremises - summary.municipalVacantPremises);
            this.instances['chart-premises-overview'] = new Chart(premEl, {
                type: 'bar',
                data: {
                    labels: ['Вільні ком.', 'Інші/зайняті', 'Безбар\'єрні', 'Публічний бізнес'],
                    datasets: [{
                        label: 'Приміщень',
                        data: [
                            summary.municipalVacantPremises,
                            occupied,
                            summary.inclusivePremises,
                            summary.publicCommercePremises
                        ],
                        backgroundColor: ['#198754', '#6c757d', '#0dcaf0', '#ffc107'],
                        borderRadius: 6
                    }]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    plugins: { legend: { display: false } },
                    scales: { y: { beginAtZero: true, ticks: { precision: 0 } } }
                }
            });
        }
    }
};