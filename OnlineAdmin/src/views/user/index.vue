<template>
  <div class="app-container">
    <div class="filter-container">
      <el-input
        v-model="listQuery.user_name"
        placeholder="User Name (empty to list all)"
        clearable
        style="width: 240px;"
        class="filter-item"
        @keyup.enter.native="handleFilter"
      />
      <el-button v-waves class="filter-item" type="primary" icon="el-icon-search" @click="handleFilter">
        Search
      </el-button>
    </div>

    <el-table
      :key="tableKey"
      v-loading="listLoading"
      :data="list"
      border
      fit
      highlight-current-row
      style="width: 100%;"
    >
      <el-table-column label="UID" prop="uid" align="center" width="100">
        <template v-slot="{row}">
          <span>{{ row.uid }}</span>
        </template>
      </el-table-column>
      <el-table-column label="User Name" min-width="160px" align="center">
        <template v-slot="{row}">
          <span>{{ row.user_name }}</span>
        </template>
      </el-table-column>
      <el-table-column label="Password Hash (MD5)" min-width="220px" align="center">
        <template v-slot="{row}">
          <span>{{ row.user_password }}</span>
        </template>
      </el-table-column>
      <el-table-column label="Created / Last Login" width="180px" align="center">
        <template v-slot="{row}">
          <span>{{ row.login_time ? parseTime(row.login_time, '{y}-{m}-{d} {h}:{i}') : '-' }}</span>
        </template>
      </el-table-column>
      <el-table-column label="Actions" align="center" width="160" class-name="small-padding fixed-width">
        <template v-slot="{row}">
          <el-button type="primary" size="mini" @click="handleUpdate(row)">
            Edit
          </el-button>
        </template>
      </el-table-column>
    </el-table>

    <pagination
      v-show="total>0"
      :total="total"
      :page.sync="listQuery.page"
      :limit.sync="listQuery.limit"
      @pagination="getList"
    />

    <el-dialog title="Update User" :visible.sync="dialogFormVisible">
      <el-form
        ref="dataForm"
        :rules="rules"
        :model="temp"
        label-position="left"
        label-width="120px"
        style="max-width: 440px; margin-left:30px;"
      >
        <el-form-item label="UID">
          <span>{{ temp.uid }}</span>
        </el-form-item>
        <el-form-item label="User Name" prop="user_name">
          <el-input v-model="temp.user_name" />
        </el-form-item>
        <el-form-item label="MD5 Password" prop="user_password">
          <el-input v-model="temp.user_password" placeholder="32-char MD5 password hash" />
        </el-form-item>
      </el-form>
      <div slot="footer" class="dialog-footer">
        <el-button @click="dialogFormVisible = false">
          Cancel
        </el-button>
        <el-button type="primary" @click="updateData()">
          Confirm
        </el-button>
      </div>
    </el-dialog>
  </div>
</template>

<script>
import waves from '@/directive/waves'
import { parseTime } from '@/utils'
import Pagination from '@/components/Pagination'
import { getUserByUserName, updateUser } from '@/api/user'

export default {
  name: 'User',
  components: { Pagination },
  directives: { waves },
  data() {
    return {
      tableKey: 0,
      list: [],
      total: 0,
      listLoading: false,
      listQuery: {
        page: 1,
        limit: 20,
        user_name: ''
      },
      temp: {
        uid: undefined,
        user_name: '',
        user_password: ''
      },
      dialogFormVisible: false,
      rules: {
        user_name: [{ required: true, message: 'user_name is required', trigger: 'blur' }],
        user_password: [{ required: true, message: 'password hash is required', trigger: 'blur' }]
      },
      parseTime: parseTime
    }
  },
  created() {
    this.getList()
  },
  methods: {
    getList() {
      this.listLoading = true
      getUserByUserName(this.listQuery).then(response => {
        this.list = response.items || []
        this.total = response.total || 0
        this.listLoading = false
      }).catch(() => {
        this.listLoading = false
      })
    },
    handleFilter() {
      this.listQuery.page = 1
      this.getList()
    },
    handleUpdate(row) {
      this.temp = Object.assign({}, row)
      this.dialogFormVisible = true
      this.$nextTick(() => {
        this.$refs['dataForm'].clearValidate()
      })
    },
    updateData() {
      this.$refs['dataForm'].validate((valid) => {
        if (valid) {
          const tempData = {
            uid: this.temp.uid,
            user_name: this.temp.user_name,
            user_password: this.temp.user_password
          }
          updateUser(tempData).then(response => {
            const index = this.list.findIndex(v => v.uid === response.uid)
            if (index !== -1) {
              this.list.splice(index, 1, response)
            }
            this.dialogFormVisible = false
            this.$notify({
              title: 'Success',
              message: 'Update Successfully',
              type: 'success',
              duration: 2000
            })
          })
        }
      })
    }
  }
}
</script>
