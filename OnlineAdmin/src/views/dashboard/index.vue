<template>
  <div class="dashboard-editor-container">
    <panel-group :panel-info-data="panelInfoData" />
    <el-row style="background:#fff;padding:16px 16px 0;margin-bottom:32px;">
      <line-chart :chart-data="loginUserChartData" />
    </el-row>

    <el-row style="background:#fff;padding:16px 16px 0;margin-bottom:32px;">
      <line-chart :chart-data="matchChartData" />
    </el-row>
  </div>
</template>

<script>
import LineChart from './components/LineChart'
import { getDashboardData } from '@/api/dashboard'
import PanelGroup from './components/PanelGroup'

export default {
  name: 'DashboardAdmin',
  components: {
    LineChart,
    PanelGroup
  },
  data() {
    return {
      loginUserChartData: { name: '每日用户登录数', date: [], actualData: [] },
      matchChartData: { name: '每日对局结算次数', date: [], actualData: [] },
      panelInfoData: [0, 0, 0, 0]
    }
  },
  created() {
    this.handleGetDashboardData()
  },
  methods: {
    handleGetDashboardData() {
      getDashboardData().then(response => {
        this.panelInfoData = [
          response.user_num || 0,
          response.admin_num || 0,
          response.match_session_num || 0,
          response.active_room_num || 0
        ]

        const loginList = response.login_user_num || []
        const loginDates = []
        const loginCounts = []
        for (let i = 0; i < loginList.length; i++) {
          const dt = new Date(loginList[i].timestamp * 1000)
          loginDates.push((dt.getMonth() + 1) + '.' + dt.getDate())
          loginCounts.push(loginList[i].count)
        }
        this.loginUserChartData = { name: '每日用户登录数', date: loginDates, actualData: loginCounts }

        const matchList = response.match_num || []
        const matchDates = []
        const matchCounts = []
        for (let i = 0; i < matchList.length; i++) {
          const dt = new Date(matchList[i].timestamp * 1000)
          matchDates.push((dt.getMonth() + 1) + '.' + dt.getDate())
          matchCounts.push(matchList[i].count)
        }
        this.matchChartData = { name: '每日对局结算次数', date: matchDates, actualData: matchCounts }
      })
    }
  }
}
</script>

<style lang="scss" scoped>
.dashboard-editor-container {
  padding: 32px;
  background-color: rgb(240, 242, 245);
  position: relative;

  .chart-wrapper {
    background: #fff;
    padding: 16px 16px 0;
    margin-bottom: 32px;
  }
}
</style>
